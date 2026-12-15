namespace PasswordManagerLocal.Android.Runtime.ForegroundService;

public sealed record AndroidServiceStartStatus(
    AndroidServiceStartPhase Phase,
    bool IsForegroundEntered,
    bool IsRuntimeReady,
    AndroidNotificationAvailability NotificationAvailability,
    bool RequiresUserAction,
    bool RequiresProcessRestart,
    string? SafeMessage);
