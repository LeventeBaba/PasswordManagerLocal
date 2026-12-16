using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;

namespace PasswordManagerLocal.Common.Tests.Fakes.Accounts;

public sealed class FakeUserAccountDeletionCleanupService : IUserAccountDeletionCleanupService
{
    private readonly IUserRepository _users;

    public FakeUserAccountDeletionCleanupService(IUserRepository users) => _users = users;




    public async Task DeleteCanonicalAndPendingStateAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _users.GetByIdAsync(userId, ct);
        if (user is null)
            return;
        await DeleteDisconnectedProfileAsync(user, ct);
    }


    public Task DeleteDisconnectedProfileAsync(User user, CancellationToken ct = default)
    {
        user.SavedKey = null;
        user.ClearEncryptedPayloads();
        _users.Delete(user);
        return Task.CompletedTask;
    }
}
