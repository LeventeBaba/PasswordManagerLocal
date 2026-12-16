using PasswordManagerLocal.Windows.Agent.Background;
using PasswordManagerLocal.Windows.Agent.Abstractions.Background;

namespace PasswordManagerLocal.Windows.Tests.Fakes.Agent;

internal sealed class FakeWindowsStartupTask : IWindowsStartupTask
{
    internal WindowsStartupTaskState State { get; set; } = WindowsStartupTaskState.Disabled;
    internal int EnableCount { get; private set; }
    internal int DisableCount { get; private set; }

    public Task<WindowsStartupTaskState> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(State);
    }


    public Task<WindowsStartupTaskState> RequestEnableAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnableCount++;
        if (State == WindowsStartupTaskState.Disabled)
            State = WindowsStartupTaskState.Enabled;
        return Task.FromResult(State);
    }


    public Task DisableAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        DisableCount++;
        if (State == WindowsStartupTaskState.Enabled)
            State = WindowsStartupTaskState.Disabled;
        return Task.CompletedTask;
    }
}
