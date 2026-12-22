using System.Data;
using Microsoft.Data.Sqlite;
using PasswordManagerLocal.Common.Backend.Abstractions.Notifications;
using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;

namespace PasswordManagerLocal.Common.Backend.Persistence;

/// <summary>A sequential use-case scope for direct SQLite repositories.</summary>
internal sealed class SqliteSession : IUnitOfWork, IDisposable
{
    private const string FlushSavepoint = "pml_flush";
    private readonly SqliteConnection _connection;
    private readonly SqliteConnectionFactory _connections;
    private readonly IBackendChangePublisher? _publisher;
    private readonly IRevocationDeliveryActivity? _deliveryActivity;
    private readonly SynchronizationEvidenceMaintenanceState? _evidenceMaintenance;
    private readonly List<SqliteMutation> _pending = [];
    private SqliteSessionTransaction? _active;
    private SqliteTransaction? _readSnapshot;
    private bool _disposed;

    public SqliteSession(SqliteConnectionFactory connections, IBackendChangePublisher? publisher = null,
        IRevocationDeliveryActivity? deliveryActivity = null, SynchronizationEvidenceMaintenanceState? evidenceMaintenance = null)
    {
        _connections = connections;
        _connection = connections.CreateConnection(enforceForeignKeys: true);
        _publisher = publisher;
        _deliveryActivity = deliveryActivity;
        _evidenceMaintenance = evidenceMaintenance;
    }

    public bool HasActiveTransaction => _active is not null;
    internal bool HasActiveReadSnapshot => _readSnapshot is not null;
    internal bool HasPendingChanges => _pending.Count != 0;

    // Repository reads and audited immediate operations use the scope's transaction.
    public async Task<SqliteCommand> CreateCommandAsync(string sql, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        var command = _connection.CreateCommand();
        command.Transaction = _active?.Native ?? _readSnapshot;
        command.CommandText = sql;
        return command;
    }


    public async Task<T> ReadSnapshotAsync<T>(Func<Task<T>> read, CancellationToken ct)
    {
        await EnsureOpenAsync(ct);
        if (_active is not null || _readSnapshot is not null)
            return await read();

        // A relationship graph spans several bounded queries and needs one consistent read view.
        using var transaction = _connection.BeginTransaction(deferred: true);
        _readSnapshot = transaction;
        try
        {
            return await read();
        }
        finally
        {
            _readSnapshot = null;
        }
    }


    public void Stage<TRow>(
        SqliteMutationOperation operation,
        string sql,
        Guid? userId,
        BackendChangeSet? changes,
        params (string Name, object? Value)[] parameters)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var rowType = typeof(TRow);
        RequireAccountId(rowType, operation, userId);
        _pending.Add(new SqliteMutation(rowType, operation, userId, changes, sql, parameters));
    }


    public IEnumerable<(T Row, SqliteMutationOperation Operation)> GetPendingRows<T>() where T : class
    {
        foreach (var mutation in _pending)
        {
            if (mutation.Row is T row)
                yield return (row, mutation.Kind);
        }
    }


    public SqliteMutationOperation? GetPendingOperation(object row) =>
        _pending.Find(mutation => ReferenceEquals(mutation.Row, row))?.Kind;


    public void DiscardPendingRow(object row)
    {
        var index = _pending.FindIndex(mutation => ReferenceEquals(mutation.Row, row));
        if (index < 0)
            return;

        _pending[index].Dispose();
        _pending.RemoveAt(index);
    }


    public void StageRow(SqliteMutation mutation)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(mutation.Row);
        RequireAccountId(mutation.RowType, mutation.Kind, mutation.UserId);
        var index = _pending.FindIndex(pending => ReferenceEquals(pending.Row, mutation.Row));
        if (index < 0)
            _pending.Add(mutation);
        else
        {
            _pending[index].Dispose();
            _pending[index] = mutation;
        }
    }


    public async Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken ct = default) =>
        await BeginTransactionAsync(discardPendingOnRollback: true, ct);


    public async Task<int> FlushWritesAsync(CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ct.ThrowIfCancellationRequested();
        var count = _pending.Count;
        if (count == 0)
            return 0;

        var changes = new BackendChangeSet();
        try
        {
            if (_active is { } active)
            {
                await FlushWithSavepointAsync(active.Native, changes, ct);
                active.Changes.Merge(changes);
                AcceptPending(active);
            }
            else
            {
                using (var transaction = await BeginTransactionAsync(discardPendingOnRollback: false, ct))
                {
                    await FlushAsync(transaction.Native, changes, ct);
                    await transaction.CommitAsync(ct);
                    AcceptPending(transaction: null);
                }
                changes.Publish(_publisher, _deliveryActivity, _evidenceMaintenance);
            }
        }
        catch (SqliteException exception) when (SqliteCapacityError.IsCapacityFailure(exception))
        {
            _evidenceMaintenance?.CapacityPressure();
            throw SqliteCapacityError.Wrap(exception);
        }
        catch (PasswordManagerLocal.Common.Core.Exceptions.StorageCapacityExceededException)
        {
            _evidenceMaintenance?.CapacityPressure();
            throw;
        }
        catch (SqliteException exception) when (IsBusy(exception))
        {
            throw new StorageWriteException(StorageWriteFailureKind.Busy, innerException: exception);
        }

        return count;
    }


    public void RunAfterCommit(Action action)
    {
        if (_active is { } transaction)
            transaction.RegisterAfterCommit(action);
        else
            action();
    }


    public void DiscardPendingWrites()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ClearPending();
    }


    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        try
        {
            _active?.Dispose();
        }
        finally
        {
            ClearPending();
            _connection.Dispose();
        }
    }


    private async Task<SqliteSessionTransaction> BeginTransactionAsync(bool discardPendingOnRollback, CancellationToken ct)
    {
        if (_active is not null || _readSnapshot is not null)
            throw new InvalidOperationException("A unit-of-work transaction is already active.");

        IDisposable? lease = null;
        try
        {
            await EnsureOpenAsync(ct);
            lease = AppDatabaseTransactionRegistry.Enter(AppDatabaseTransactionRegistry.GetDatabaseKey(_connection));
            var transaction = _connection.BeginTransaction(deferred: false);
            _active = new SqliteSessionTransaction(this, transaction, lease, discardPendingOnRollback);
            lease = null;
            return _active;
        }
        catch (SqliteException exception) when (SqliteCapacityError.IsCapacityFailure(exception))
        {
            _evidenceMaintenance?.CapacityPressure();
            throw SqliteCapacityError.Wrap(exception);
        }
        catch (SqliteException exception) when (IsBusy(exception))
        {
            throw new StorageWriteException(StorageWriteFailureKind.Busy, innerException: exception);
        }
        finally
        {
            lease?.Dispose();
        }
    }


    private async Task FlushWithSavepointAsync(SqliteTransaction transaction, BackendChangeSet changes, CancellationToken ct)
    {
        transaction.Save(FlushSavepoint);
        try
        {
            await FlushAsync(transaction, changes, ct);
            ct.ThrowIfCancellationRequested();
            transaction.Release(FlushSavepoint);
        }
        catch (Exception failure)
        {
            try
            {
                transaction.Rollback(FlushSavepoint);
                transaction.Release(FlushSavepoint);
            }
            catch (Exception rollbackFailure)
            {
                // SQLite may already have rolled back the entire transaction on a fatal error.
                // Retire this scope rather than risk committing work with an unknown rollback state.
                try { Dispose(); }
                catch (Exception disposeFailure)
                {
                    throw new AggregateException(failure, rollbackFailure, disposeFailure);
                }
                throw new AggregateException(failure, rollbackFailure);
            }
            throw;
        }
    }


    private async Task FlushAsync(SqliteTransaction transaction, BackendChangeSet changes, CancellationToken ct)
    {
        await ValidateAccountWritesAsync(transaction, ct);
        foreach (var mutation in _pending)
        {
            await mutation.ExecuteAsync(_connection, transaction, ct);
            if (mutation.Changes is { } mutationChanges)
                changes.Merge(mutationChanges);
        }
    }


    private async Task ValidateAccountWritesAsync(SqliteTransaction transaction, CancellationToken ct)
    {
        HashSet<Guid> userIds = [];
        HashSet<Guid> stagedBarriers = [];
        foreach (var mutation in _pending)
        {
            if (mutation.Kind == SqliteMutationOperation.Delete ||
                mutation.UserId is not Guid userId || userId == Guid.Empty)
                continue;

            if (mutation.RowType == typeof(User) || mutation.RowType == typeof(UserLoginIdentityState))
                userIds.Add(userId);
            else if (mutation.RowType == typeof(DeletedUserBarrier))
                stagedBarriers.Add(userId);
        }
        if (userIds.Count == 0)
            return;

        using var command = _connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """SELECT EXISTS (SELECT 1 FROM "DeletedUserBarriers" WHERE "UserId" = $userId);""";
        var parameter = command.Parameters.Add("$userId", SqliteType.Text);
        foreach (var userId in userIds)
        {
            ct.ThrowIfCancellationRequested();
            parameter.Value = userId;
            if (stagedBarriers.Contains(userId) || (long)(await command.ExecuteScalarAsync(ct))! != 0)
            {
                throw new InvalidOperationException(
                    "A permanent account-deletion barrier prevents recreating or updating this user identity.");
            }
        }
    }


    private async Task EnsureOpenAsync(CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ct.ThrowIfCancellationRequested();
        if (_connection.State != ConnectionState.Open)
            await _connection.OpenAsync(ct);
        else if (_active is null && _readSnapshot is null)
            _connections.TryRelieveWalPressure(_connection);
        ct.ThrowIfCancellationRequested();
    }


    private void AcceptPending(SqliteSessionTransaction? transaction)
    {
        foreach (var mutation in _pending)
        {
            if (mutation.Settle is not { } settle)
                continue;

            settle(true);
            transaction?.RegisterRollback(settle);
        }
        ClearPending();
    }


    private static void RequireAccountId(Type rowType, SqliteMutationOperation operation, Guid? userId)
    {
        if (operation != SqliteMutationOperation.Delete && userId is null &&
            (rowType == typeof(User) || rowType == typeof(UserLoginIdentityState) || rowType == typeof(DeletedUserBarrier)))
        {
            throw new ArgumentNullException(nameof(userId), "This row write requires its account identity.");
        }
    }


    private void ClearPending()
    {
        foreach (var mutation in _pending)
            mutation.Dispose();
        _pending.Clear();
    }


    internal void ReportTransactionCapacityPressure() => _evidenceMaintenance?.CapacityPressure();


    internal void DetachTransaction() => _active = null;


    internal void DiscardPendingChanges() => ClearPending();


    internal void PublishTransactionChanges(BackendChangeSet changes) =>
        changes.Publish(_publisher, _deliveryActivity, _evidenceMaintenance);


    internal static bool IsBusy(SqliteException exception) => exception.SqliteErrorCode is 5 or 6;
}
