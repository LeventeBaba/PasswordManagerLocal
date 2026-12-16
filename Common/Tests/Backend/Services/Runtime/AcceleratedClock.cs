using PasswordManagerLocal.Common.Backend.Sync;

namespace PasswordManagerLocal.Common.Tests.Backend.Services.Runtime;

internal sealed class AcceleratedClock : TimeProvider
{
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        TimeProvider.System.CreateTimer(callback, state, Scale(dueTime), Scale(period));


    private static TimeSpan Scale(TimeSpan value) => value == Timeout.InfiniteTimeSpan ? value
        : TimeSpan.FromMilliseconds(Math.Max(1, value.TotalMilliseconds / 100));
}
