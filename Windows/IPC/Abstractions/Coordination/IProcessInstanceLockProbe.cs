namespace PasswordManagerLocal.Windows.IPC.Abstractions.Coordination;

public interface IProcessInstanceLockProbe
{
    ProcessInstanceLockProbeResult Probe();
}