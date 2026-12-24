using PasswordManagerLocal.Common.Backend.Abstractions.Security;
using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Security;

namespace PasswordManagerLocal.Common.Tests.TestInfrastructure.Services.TestDoubles;

internal sealed class FakeRememberedKeyProtection : IRememberedKeyProtection
{
    public RememberedKeyMode Mode { get; set; }
    public bool CancelPrompt { get; set; }
    public bool PermanentlyInvalid { get; set; }
    public int ProtectCalls { get; private set; }
    public int UnprotectCalls { get; private set; }
    public int DisabledReports { get; private set; }
    public int RetireCalls { get; private set; }


    public RememberedKeyMode GetPreferredMode() => Mode;


    public Task<byte[]?> ProtectAsync(User user, RememberedKeyMode mode, byte[] rawKey, CancellationToken ct)
    {
        ProtectCalls++;
        return Task.FromResult(CancelPrompt ? null : RememberedKeyBlob.Pack(
            mode, new byte[RememberedKeyBlob.NonceLength], rawKey));
    }


    public Task<byte[]?> UnprotectAsync(User user, byte[] savedKey, CancellationToken ct)
    {
        UnprotectCalls++;
        if (PermanentlyInvalid)
            throw new RememberedKeyInvalidException();

        return Task.FromResult(CancelPrompt ? null : savedKey.AsSpan(
            RememberedKeyBlob.HeaderLength + RememberedKeyBlob.NonceLength).ToArray());
    }


    public bool IsLegacyRecordInvalid(byte[] savedKey, Exception failure) => false;


    public void Retire(Guid userId, long keyEpoch, RememberedKeyMode mode) => RetireCalls++;


    public void ReportDisabled() => DisabledReports++;
}
