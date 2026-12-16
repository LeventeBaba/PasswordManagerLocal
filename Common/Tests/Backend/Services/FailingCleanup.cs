using Google.Protobuf;
using Microsoft.Data.Sqlite;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

internal sealed class FailingCleanup : IUserAccountDeletionCleanupService
{
    public Task DeleteCanonicalAndPendingStateAsync(Guid userId, CancellationToken ct = default) =>
        throw new InvalidOperationException("injected-cleanup-failure");


    public Task DeleteDisconnectedProfileAsync(User user, CancellationToken ct = default) =>
        throw new InvalidOperationException("injected-cleanup-failure");
}
