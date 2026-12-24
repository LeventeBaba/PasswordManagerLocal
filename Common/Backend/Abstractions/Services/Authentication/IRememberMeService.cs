using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Security;

namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;

public interface IRememberMeService
{
    Task<IReadOnlyList<Guid>> RestoreRememberedSessionsAsync(CancellationToken ct = default);


    Task<Guid> InitializeRememberMeSessionAsync(Guid userId, CancellationToken ct = default);


    Task SetRememberMeAsync(Guid token, bool rememberMe, CancellationToken ct = default);


    Task<bool> PrepareSavedKeyAsync(User user, bool rememberMe, EncryptionKey key, CancellationToken ct);


    void RetireSavedKeyWhenReplaced(User user, long oldEpoch, RememberedKeyMode oldMode);
}
