using PasswordManagerLocal.Common.Backend.Models;

namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;

public interface IUserAccountDeletionCleanupService
{
    Task DeleteCanonicalAndPendingStateAsync(Guid userId, CancellationToken ct = default);


    Task DeleteDisconnectedProfileAsync(User user, CancellationToken ct = default);
}
