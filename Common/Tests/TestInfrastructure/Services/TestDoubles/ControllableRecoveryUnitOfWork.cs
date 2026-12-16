using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;

namespace PasswordManagerLocal.Common.Tests.TestInfrastructure.Services.TestDoubles;

internal sealed class ControllableRecoveryUnitOfWork(IUnitOfWork inner) : IUnitOfWork
{
    public Func<CancellationToken, Task>? BeforeCommitAsync { get; set; }
    public async Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken ct = default) =>
        new ControllableRecoveryTransaction(await inner.BeginTransactionAsync(ct), this);


    public Task<int> FlushWritesAsync(CancellationToken ct = default) => inner.FlushWritesAsync(ct);


    public void DiscardPendingWrites() => inner.DiscardPendingWrites();
}
