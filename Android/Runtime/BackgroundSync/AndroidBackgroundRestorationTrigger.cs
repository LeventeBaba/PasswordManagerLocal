namespace PasswordManagerLocal.Android.Runtime.BackgroundSync;

public enum AndroidBackgroundRestorationTrigger
{
    Unsupported,
    BootCompleted,
    PackageReplaced,
    StickyServiceRestart
}
