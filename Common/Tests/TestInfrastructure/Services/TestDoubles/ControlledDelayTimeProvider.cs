using System.Threading.Channels;

namespace PasswordManagerLocal.Common.Tests.TestInfrastructure.Services.TestDoubles;

/// <summary>One-shot delay gates. Only the test can fire a registered timer; no wall-clock retries.</summary>
internal sealed class ControlledDelayTimeProvider : TimeProvider
{
    private readonly Channel<ControlledDelayTimer> _registrations = Channel.CreateBounded<ControlledDelayTimer>(64);
    private int _active;
    public int ActiveTimers => Volatile.Read(ref _active);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        if (period != Timeout.InfiniteTimeSpan) throw new NotSupportedException("Only one-shot delays are supported.");
        var timer = new ControlledDelayTimer(ReleaseTimer, callback, state, dueTime);
        Interlocked.Increment(ref _active);
        if (dueTime != Timeout.InfiniteTimeSpan && !_registrations.Writer.TryWrite(timer))
        {
            timer.Dispose();
            throw new InvalidOperationException("The test has not consumed its timer registrations.");
        }
        return timer;
    }


    public async Task<ControlledDelayTimer> NextAsync(TimeSpan? expected = null)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (true)
        {
            var timer = await _registrations.Reader.ReadAsync(timeout.Token);
            if (timer.IsDisposed) continue;
            if (expected.HasValue && timer.DueTime != expected.Value)
                throw new InvalidOperationException($"Expected delay {expected}, registered {timer.DueTime}.");
            return timer;
        }
    }


    private void ReleaseTimer() => Interlocked.Decrement(ref _active);
}
