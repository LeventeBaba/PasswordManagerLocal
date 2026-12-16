namespace PasswordManagerLocal.Common.Core.Models.BackgroundSync;

public enum BackgroundSyncOperationalState
{
    Unspecified = 0,
    Disabled,
    EnabledIdle,
    Starting,
    Running,
    DegradedRetrying,
    RestartRequired,
    Unavailable
}
