using global::PasswordManagerLocal.Common.Tests.TestInfrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Text;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

internal sealed class LoginDelayTimeProvider : TimeProvider
{
    public List<TimeSpan> RequestedDelays { get; } = [];

    public override long GetTimestamp() => 0;


    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        RequestedDelays.Add(dueTime);
        return base.CreateTimer(callback, state, TimeSpan.Zero, period);
    }
}
