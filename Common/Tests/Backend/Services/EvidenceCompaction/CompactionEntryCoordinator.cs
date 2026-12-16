using Microsoft.Data.Sqlite;
using PasswordManagerLocal.Common.Backend.Persistence;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Internal.Serialization;
using PasswordManagerLocal.Common.Backend.Services.Accounts;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using static PasswordManagerLocal.Common.Tests.TestInfrastructure.RevocationReceiptTestSupport;

namespace PasswordManagerLocal.Common.Tests.Backend.Services.EvidenceCompaction;

internal sealed class CompactionEntryCoordinator(Func<Task> beforeEntry) : IUserLifecycleCoordinator
{
    private readonly UserLifecycleCoordinatorService _inner = new();
    public async Task<T> ExecuteAsync<T>(Guid userId, Func<CancellationToken, Task<T>> action, CancellationToken ct = default)
    {
        await beforeEntry();
        return await _inner.ExecuteAsync(userId, action, ct);
    }


    public Task ExecuteAsync(Guid userId, Func<CancellationToken, Task> action, CancellationToken ct = default) =>
        ExecuteAsync<object?>(userId, async token => { await action(token); return null; }, ct);
}
