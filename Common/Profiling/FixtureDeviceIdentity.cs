using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using NSec.Cryptography;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Devices;
using PasswordManagerLocal.Common.Core.Models.Devices;

namespace PasswordManagerLocal.Common.Profiling;

internal sealed class FixtureDeviceIdentity(Guid deviceId, Guid instanceId, DateTimeOffset createdAt) : IDeviceIdentityService, IDisposable
{
    private readonly Key _signingKey = Key.Create(SignatureAlgorithm.Ed25519);

    public Guid LocalDeviceId { get; } = deviceId;
    public Guid OriginInstanceId { get; } = instanceId;
    public DateTimeOffset CreatedAt { get; } = createdAt;
    public string DeviceIdHex => LocalDeviceId.ToString("N");
    public DeviceType DeviceType => DeviceType.WindowsPc;
    public bool IsInitialized => true;
    public bool IsSyncOn => false;
    public byte[] AgreementPublicKey { get; } = CreateAgreementPublicKey();
    public byte[] SignPublicKey => _signingKey.PublicKey.Export(KeyBlobFormat.RawPublicKey);
    public string FingerprintHex => Convert.ToHexStringLower(SHA256.HashData(SignPublicKey));
    public X509Certificate2 Certificate => throw new NotSupportedException();

    public Task InitializeAsync(CancellationToken ct = default) => Task.CompletedTask;


    public Task SetSyncOnAsync(bool isSyncOn, CancellationToken ct = default) => throw new NotSupportedException();


    public byte[] Sign(ReadOnlySpan<byte> data) => SignatureAlgorithm.Ed25519.Sign(_signingKey, data);


    public byte[] EncryptForDevice(byte[] plaintext, byte[] recipientAgreementPublicKey, byte[] associatedData,
        out byte[] ephemeralPublicKey, out byte[] nonce, out byte[] tag) => throw new NotSupportedException();


    public byte[] DecryptFromDevice(byte[] ciphertext, byte[] senderEphemeralPublicKey, byte[] nonce,
        byte[] tag, byte[] associatedData) => throw new NotSupportedException();


    public string GetFingerprintHex(X509Certificate2 cert) => throw new NotSupportedException();


    public void Dispose() => _signingKey.Dispose();


    private static byte[] CreateAgreementPublicKey()
    {
        using var key = Key.Create(KeyAgreementAlgorithm.X25519);
        return key.PublicKey.Export(KeyBlobFormat.RawPublicKey);
    }
}
