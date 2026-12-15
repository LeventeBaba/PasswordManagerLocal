using System.Security.Cryptography;
using PasswordManagerLocal.Common.Backend.Abstractions.Security;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Abstractions.Sync.Discovery;
using PasswordManagerLocal.Common.Backend.Models.Runtime;

namespace PasswordManagerLocal.Common.Profiling;

internal sealed class ProfilingEnvironment : IKeyProtector, ILocalDiscoveryNetworkLease, IBackendExecutionProfileProvider, IDisposable
{
    private const int NonceBytes = 12;
    private const int TagBytes = 16;
    private const int HeaderBytes = NonceBytes + TagBytes;
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);

    public BackendExecutionProfile? Current => null;
    public bool IsInteractive => false;
    public bool IsEnrollmentAllowed => false;

    public event EventHandler? ProfileChanged
    {
        add { }
        remove { }
    }

    public ValueTask AcquireAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();


    public ValueTask ReleaseAsync() => ValueTask.CompletedTask;


    public byte[] Protect(ReadOnlySpan<byte> plaintext)
    {
        var result = new byte[HeaderBytes + plaintext.Length];
        var nonce = result.AsSpan(0, NonceBytes);
        RandomNumberGenerator.Fill(nonce);
        using var cipher = new AesGcm(_key, TagBytes);
        cipher.Encrypt(nonce, plaintext, result.AsSpan(HeaderBytes), result.AsSpan(NonceBytes, TagBytes));
        return result;
    }


    public byte[] Unprotect(ReadOnlySpan<byte> protectedBlob)
    {
        if (protectedBlob.Length < HeaderBytes)
            throw new CryptographicException("The profiling key blob is incomplete.");

        var plaintext = new byte[protectedBlob.Length - HeaderBytes];
        using var cipher = new AesGcm(_key, TagBytes);
        cipher.Decrypt(protectedBlob[..NonceBytes], protectedBlob[HeaderBytes..],
            protectedBlob[NonceBytes..HeaderBytes], plaintext);
        return plaintext;
    }


    public void Dispose() => CryptographicOperations.ZeroMemory(_key);
}
