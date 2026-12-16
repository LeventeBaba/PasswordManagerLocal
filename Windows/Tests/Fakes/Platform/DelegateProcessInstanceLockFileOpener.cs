using PasswordManagerLocal.Windows.IPC.Coordination;

namespace PasswordManagerLocal.Windows.Tests.Fakes.Platform;

internal sealed class DelegateProcessInstanceLockFileOpener : IProcessInstanceLockFileOpener
{
    private readonly Func<string, Stream?> _open;

    public DelegateProcessInstanceLockFileOpener(Func<string, Stream?> open)
    {
        _open = open ?? throw new ArgumentNullException(nameof(open));
    }




    public Stream? OpenExclusive(string lockFilePath) => _open(lockFilePath);
}
