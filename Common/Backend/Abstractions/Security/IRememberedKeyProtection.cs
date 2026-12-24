using PasswordManagerLocal.Common.Backend.Models;

namespace PasswordManagerLocal.Common.Backend.Abstractions.Security;

/// <summary>Optional foreground protection for per-profile saved vault keys.</summary>
public interface IRememberedKeyProtection
{
    RememberedKeyMode GetPreferredMode();


    Task<byte[]?> ProtectAsync(User user, RememberedKeyMode mode, byte[] rawKey, CancellationToken ct);


    Task<byte[]?> UnprotectAsync(User user, byte[] savedKey, CancellationToken ct);


    bool IsLegacyRecordInvalid(byte[] savedKey, Exception failure);


    void Retire(Guid userId, long keyEpoch, RememberedKeyMode mode);


    void ReportDisabled();
}
