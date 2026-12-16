using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;

namespace PasswordManagerLocal.Common.Tests.TestInfrastructure.Services.TestDoubles;

internal sealed class ControllableRecoveryTransaction(IUnitOfWorkTransaction inner, ControllableRecoveryUnitOfWork owner) : IUnitOfWorkTransaction
{
    public async Task CommitAsync(CancellationToken ct = default)
    {
        if (owner.BeforeCommitAsync is { } callback) await callback(ct);
        await inner.CommitAsync(ct);
    }


    public Task RollbackAsync(CancellationToken ct = default) => inner.RollbackAsync(ct);


    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
