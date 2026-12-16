using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Models.Encrypted;
using PasswordManagerLocal.Common.Backend.Persistence;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

internal sealed class ClockWriteGate(ISyncVersionClockStore store) : ISyncVersionClockStore
{
    private int _armed;
    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public string DatabaseKey => store.DatabaseKey;

    public void Arm() => Volatile.Write(ref _armed, 1);


    public SyncVersionClockState? Read(int? timeoutSeconds = null) => store.Read(timeoutSeconds);


    public bool TryWrite(SyncVersionClockState state, long? expectedVersion, int? timeoutSeconds = null)
    {
        if (Interlocked.Exchange(ref _armed, 0) == 1)
        {
            Entered.TrySetResult();
            Release.Task.GetAwaiter().GetResult();
        }
        return store.TryWrite(state, expectedVersion, timeoutSeconds);
    }
}
