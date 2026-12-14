namespace PasswordManagerLocal.Common.Backend.Models.Runtime;

public enum InteractiveSessionLifecycleState
{
    None,
    Opening,
    Active,
    Closing,
    CleanupFailed
}
