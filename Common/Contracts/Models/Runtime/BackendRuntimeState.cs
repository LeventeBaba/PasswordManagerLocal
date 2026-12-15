namespace PasswordManagerLocal.Common.Contracts.Models.Runtime;

public enum BackendRuntimeState
{
    NotStarted,
    Starting,
    Ready,
    WaitingForDeviceUnlock,
    Failed,
    Stopping,
    Stopped
}
