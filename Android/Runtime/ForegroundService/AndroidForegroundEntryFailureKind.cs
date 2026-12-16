namespace PasswordManagerLocal.Android.Runtime.ForegroundService;

public enum AndroidForegroundEntryFailureKind
{
    None,
    NotificationManagerUnavailable,
    NotificationChannelUnavailable,
    ForegroundStartRejected,
    NotificationPostingFailed
}
