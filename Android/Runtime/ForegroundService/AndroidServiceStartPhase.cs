namespace PasswordManagerLocal.Android.Runtime.ForegroundService;

public enum AndroidServiceStartPhase
{
    Stopped,
    ServiceRequested,
    ServiceStarting,
    ForegroundEntered,
    RuntimeReady,
    DeferredUntilUnlock,
    NotificationUnavailable,
    ForegroundStartRejected,
    RuntimeStartupFailed,
    RuntimeUnsafe
}
