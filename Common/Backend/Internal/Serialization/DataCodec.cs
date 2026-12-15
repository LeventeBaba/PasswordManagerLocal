using PasswordManagerLocal.Common.Backend.Constants;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Utils;
using System.Buffers;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace PasswordManagerLocal.Common.Backend.Internal.Serialization;

internal static class DataCodec
{
    internal static async Task<byte[]> SerializeCompressEncryptAsync<T>(
        T value,
        EncryptionKey key,
        JsonTypeInfo<T> typeInfo,
        int level = 11,
        byte[]? associatedData = null,
        int aesFrameSize = CryptographyConstants.DefaultAesFrameSizeBytes,
        CancellationToken ct = default) where T : class
    {
        await using var producer = new ChannelStream();
        using var cipherOutput = new MemoryStream();
        using var boundedCipherOutput = new CapacityLimitedStream(cipherOutput, StorageCapacityConstants.MaxLargeRowBytes);
        var encryptionTask = EncryptFromPipeAsync(producer, boundedCipherOutput, key, associatedData, aesFrameSize);

        try
        {
            await using (var compressionStream = await CompressionUtil.OpenWriteAsync(producer, level, leaveOpen: true))
            {
                using var boundedPlaintext = new CapacityLimitedStream(compressionStream, StorageCapacityConstants.MaxDecodedUserDataBytes);
                UtcDateTimeUtil.NormalizeObjectGraph(value, typeInfo);
                await JsonSerializer.SerializeAsync(boundedPlaintext, value, typeInfo, ct);
                await compressionStream.FlushAsync(ct);
            }

            producer.CompleteWriting();
            await encryptionTask;
            return cipherOutput.ToArray();
        }
        catch (Exception ex)
        {
            producer.CompleteWriting(ex);
            try
            {
                await encryptionTask;
            }
            catch (PasswordManagerLocal.Common.Contracts.Exceptions.StorageCapacityExceededException)
            {
                // The output limit can fail in the consumer while compression is writing.
                // Report that cause rather than the producer's resulting closed-channel error.
                throw;
            }
            catch
            {
                // Preserve the original serialization/compression failure.
            }

            throw;
        }
    }


    private static async Task EncryptFromPipeAsync(ChannelStream producer, Stream output, EncryptionKey key,
        byte[]? associatedData, int frameSize)
    {
        try { await AES256.EncryptToStreamAsync(producer, output, key, associatedData, frameSize); }
        catch (Exception failure)
        {
            // A failed consumer must release a producer waiting for room in the bounded pipe.
            producer.CompleteWriting(failure);
            throw;
        }
    }


    internal static async Task<T?> DecryptDecompressDeserializeAsync<T>(
        byte[] blob,
        EncryptionKey key,
        JsonTypeInfo<T> typeInfo,
        byte[]? associatedData = null,
        CancellationToken ct = default) where T : class
    {
        if (blob.Length > StorageCapacityConstants.MaxLargeRowBytes) return null;
        using var input = new MemoryStream(blob, writable: false);
        await using var plaintextPipe = new ChannelStream();
        var decryptionTask = DecryptIntoPipeAsync(input, plaintextPipe, key, associatedData);

        try
        {
            await using var decompressionStream = await CompressionUtil.OpenReadAsync(plaintextPipe, leaveOpen: true);
            using var boundedPlaintext = new CapacityLimitedStream(decompressionStream, StorageCapacityConstants.MaxDecodedUserDataBytes);
            var value = await JsonSerializer.DeserializeAsync(boundedPlaintext, typeInfo, ct);

            // Consume the complete authenticated and compressed stream before accepting
            // the decoded object. This both authenticates every AES-GCM frame and prevents
            // the bounded producer pipe from being left blocked if the JSON reader finishes
            // before the producer has emitted its final segment.
            await DrainSensitiveStreamAsync(boundedPlaintext, ct);
            await decryptionTask;

            return value is null ? null : UtcDateTimeUtil.NormalizeObjectGraph(value, typeInfo);
        }
        catch
        {
            // A failed decoder may stop reading while decryption is still blocked on a full
            // bounded pipe. Dispose the pipe first so queued plaintext is zeroed and the
            // producer is released, then observe its completion without changing the codec's
            // existing null-on-invalid-input contract.
            await plaintextPipe.DisposeAsync();
            await decryptionTask;
            return null;
        }
    }


    private static async Task DrainSensitiveStreamAsync(Stream stream, CancellationToken ct)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(81920);
        try
        {
            while (await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct) != 0)
            {
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }
    }


    private static async Task DecryptIntoPipeAsync(
        Stream input,
        ChannelStream plaintextPipe,
        EncryptionKey key,
        byte[]? associatedData)
    {
        try
        {
            await AES256.DecryptToStreamAsync(input, plaintextPipe, key, associatedData);
            plaintextPipe.CompleteWriting();
        }
        catch (Exception ex)
        {
            // Preserve the existing codec contract: decryption/decoding failures are
            // observed by the reader and result in a null decoded value rather than
            // escaping as a separate background-task exception.
            plaintextPipe.CompleteWriting(ex);
        }
    }
}
