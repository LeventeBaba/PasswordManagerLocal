using Microsoft.Data.Sqlite;
using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;

namespace PasswordManagerLocal.Common.Backend.Persistence;

internal sealed class SqliteSessionTransaction(
    SqliteSession owner,
    SqliteTransaction transaction,
    IDisposable registryLease,
    bool discardPendingOnRollback) : IUnitOfWorkTransaction, IDisposable
{
    private readonly List<Action<bool>> _rollbackActions = [];
    private readonly List<Action> _afterCommitActions = [];
    private bool _completed;

    public SqliteTransaction Native => transaction;
    public BackendChangeSet Changes { get; } = new();

    public void RegisterRollback(Action<bool> settle) => _rollbackActions.Add(settle);


    public void RegisterAfterCommit(Action action) => _afterCommitActions.Add(action);


    public async Task CommitAsync(CancellationToken ct = default)
    {
        if (_completed)
            throw new InvalidOperationException("The unit-of-work transaction has already completed.");
        ct.ThrowIfCancellationRequested();
        try
        {
            await transaction.CommitAsync(ct);
        }
        catch (SqliteException exception) when (SqliteCapacityError.IsCapacityFailure(exception))
        {
            owner.ReportTransactionCapacityPressure();
            throw SqliteCapacityError.Wrap(exception);
        }
        catch (SqliteException exception) when (SqliteSession.IsBusy(exception))
        {
            // A busy COMMIT can be retried or rolled back by the caller.
            throw new StorageWriteException(StorageWriteFailureKind.Busy, innerException: exception);
        }

        Complete(committed: true);
    }


    public async Task RollbackAsync(CancellationToken ct = default)
    {
        if (_completed)
            return;

        ct.ThrowIfCancellationRequested();
        await transaction.RollbackAsync(ct);
        Complete(committed: false);
    }


    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }


    public void Dispose()
    {
        if (!_completed)
            Complete(committed: false);
    }


    private void Complete(bool committed)
    {
        _completed = true;
        try
        {
            // Disposing a live provider transaction rolls back any uncommitted work.
            transaction.Dispose();
        }
        catch
        {
            // A failed rollback leaves the connection unsuitable for more use.
            owner.Dispose();
            throw;
        }
        finally
        {
            owner.DetachTransaction();
            registryLease.Dispose();
            if (!committed)
            {
                for (var index = _rollbackActions.Count - 1; index >= 0; index--)
                    _rollbackActions[index](false);
                if (discardPendingOnRollback)
                    owner.DiscardPendingChanges();
            }
            _rollbackActions.Clear();
            if (committed)
            {
                owner.PublishTransactionChanges(Changes);
                foreach (var action in _afterCommitActions)
                    action();
            }
            _afterCommitActions.Clear();
        }
    }
}
