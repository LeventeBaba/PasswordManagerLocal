namespace PasswordManagerLocal.Android.Runtime.ForegroundService;

public enum AndroidForegroundNotificationState
{
    BackgroundSynchronizationStarting = 0,
    BackgroundSynchronizationActive = 1,
    WaitingForDeviceUnlock = 2
}
