using PasswordManagerLocal.Common.Backend.Models;

namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Recovery;

public interface IUserRecoverySessionService
{
    Task RefreshOrInvalidateAsync(User user, CancellationToken ct = default);
}
