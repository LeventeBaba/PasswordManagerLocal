using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;

namespace PasswordManagerLocal.Common.Tests.Fakes.Persistence;

public sealed class FakeUnitOfWork : IUnitOfWork
{
    public int FlushCalls { get; private set; }
    public int TransactionCalls { get; private set; }

    public Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken ct = default)
    {
        TransactionCalls++;
        return Task.FromResult<IUnitOfWorkTransaction>(new FakeUnitOfWorkTransaction());
    }


    public Task<int> FlushWritesAsync(CancellationToken ct = default)
    {
        FlushCalls++;
        return Task.FromResult(1);
    }


    public void DiscardPendingWrites()
    {
    }

}
