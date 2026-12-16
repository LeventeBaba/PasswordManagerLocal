namespace PasswordManagerLocal.Windows.IPC.Abstractions.Coordination;

public interface IProcessInstanceLockFileOpener
{
    Stream? OpenExclusive(string lockFilePath);
}
