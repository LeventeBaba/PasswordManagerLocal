using PasswordManagerLocal.Common.Backend.Models.Encrypted;
using PasswordManagerLocal.Common.Backend.Security;
using System.Security.Cryptography;
using System.Text.Json.Serialization.Metadata;
using static PasswordManagerLocal.Common.Backend.Utils.DataCodec;

namespace PasswordManagerLocal.Common.Backend.Utils;

internal static class UserDataBlobCodec
{
    internal sealed record EncryptedBundle(byte[] Root, byte[]? General, byte[]? Passwords, byte[]? Devices)
    {
        public void Clear()
        {
            CryptographicOperations.ZeroMemory(Root);
            if (General is not null)
                CryptographicOperations.ZeroMemory(General);
            if (Passwords is not null)
                CryptographicOperations.ZeroMemory(Passwords);
            if (Devices is not null)
                CryptographicOperations.ZeroMemory(Devices);
        }
    }

    public static async Task<EncryptedBundle> EncryptBundleAsync(
        UserDataBundle bundle,
        EncryptionKey userKey,
        UserDataBlobKind childBlobs,
        CancellationToken ct)
    {
        var root = bundle.UserData;
        var json = BackendJsonSerializerContext.Default;
        var generalTask = childBlobs.HasFlag(UserDataBlobKind.General)
            ? EncryptChildAsync(bundle.GeneralUserData, root.GeneralUserDataKey, json.GeneralUserData, ct)
            : null;
        var passwordsTask = childBlobs.HasFlag(UserDataBlobKind.Passwords)
            ? EncryptChildAsync(bundle.UserPasswordsData, root.UserPasswordsDataKey, json.UserPasswordsData, ct)
            : null;
        var devicesTask = childBlobs.HasFlag(UserDataBlobKind.Devices)
            ? EncryptChildAsync(bundle.UserDevicesData, root.UserDevicesDataKey, json.UserDevicesData, ct)
            : null;
        var rootTask = SerializeCompressEncryptAsync(root, userKey, json.UserData, ct: ct);

        var tasks = new List<Task<byte[]>>(4) { rootTask };
        if (generalTask is not null)
            tasks.Add(generalTask);
        if (passwordsTask is not null)
            tasks.Add(passwordsTask);
        if (devicesTask is not null)
            tasks.Add(devicesTask);

        try
        {
            await Task.WhenAll(tasks);
            return new EncryptedBundle(rootTask.Result, generalTask?.Result, passwordsTask?.Result, devicesTask?.Result);
        }
        catch
        {
            foreach (var task in tasks)
            {
                if (task.IsCompletedSuccessfully)
                    CryptographicOperations.ZeroMemory(task.Result);
            }
            throw;
        }
    }

    public static async Task<T> DecryptChildAsync<T>(
        byte[] ciphertext,
        byte[] rawKey,
        JsonTypeInfo<T> typeInfo,
        CancellationToken ct) where T : class
    {
        if (ciphertext.Length == 0 || rawKey.Length == 0)
            throw new UnauthorizedAccessException();

        using var key = EncryptionKey.FromRaw(rawKey);
        return await DecryptDecompressDeserializeAsync(ciphertext, key, typeInfo, ct: ct)
            ?? throw new UnauthorizedAccessException();
    }

    public static async Task<T> DecryptAndVerifyChildAsync<T>(
        byte[] ciphertext,
        byte[] rawKey,
        JsonTypeInfo<T> typeInfo,
        Action<T> verify,
        CancellationToken ct) where T : class, IDisposable
    {
        var data = await DecryptChildAsync(ciphertext, rawKey, typeInfo, ct);
        try
        {
            verify(data);
            return data;
        }
        catch
        {
            data.Dispose();
            throw;
        }
    }

    private static async Task<byte[]> EncryptChildAsync<T>(
        T value,
        byte[] rawKey,
        JsonTypeInfo<T> typeInfo,
        CancellationToken ct) where T : class
    {
        using var key = EncryptionKey.FromRaw(rawKey);
        return await SerializeCompressEncryptAsync(value, key, typeInfo, ct: ct);
    }
}
