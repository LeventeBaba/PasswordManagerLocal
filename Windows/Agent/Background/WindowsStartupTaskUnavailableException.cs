namespace PasswordManagerLocal.Windows.Agent.Background;

public sealed class WindowsStartupTaskUnavailableException(WindowsStartupTaskState state)
    : InvalidOperationException("Windows has not enabled the package startup task.")
{
    public WindowsStartupTaskState State { get; } = state;
}
