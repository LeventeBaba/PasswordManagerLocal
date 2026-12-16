namespace PasswordManagerLocal.Common.Tests.TestInfrastructure.Services.TestDoubles;

internal sealed class ControlledDelayTimer(Action release, TimerCallback callback, object? state, TimeSpan dueTime) : ITimer
{
    private int _disposed;
    public TimeSpan DueTime => dueTime;
    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;
    public void Fire()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        release();
        callback(state);
    }


    public bool Change(TimeSpan due, TimeSpan period) => throw new NotSupportedException();


    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0) release();
    }


    public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
}
