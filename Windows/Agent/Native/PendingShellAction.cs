namespace PasswordManagerLocal.Windows.Agent.Native;

internal sealed class PendingShellAction
{
    internal PendingShellAction(Action execute, Action reject)
    {
        Execute = execute ?? throw new ArgumentNullException(nameof(execute));
        Reject = reject ?? throw new ArgumentNullException(nameof(reject));
    }

    internal Action Execute { get; }
    internal Action Reject { get; }
}
