namespace PasswordManagerLocal.Common.Backend.Abstractions.Persistence;

public interface IUnitOfWork
{
    Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken ct = default);


    Task<int> FlushWritesAsync(CancellationToken ct = default);


    void RunAfterCommit(Action action) => action();


    void DiscardPendingWrites();
}
