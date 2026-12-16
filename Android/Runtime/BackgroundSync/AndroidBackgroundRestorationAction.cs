namespace PasswordManagerLocal.Android.Runtime.BackgroundSync;

public enum AndroidBackgroundRestorationAction
{
    Ignore,
    WaitForEligibleLaunch,
    DeferUntilUnlock,
    ReadPersistedSetting,
    RequestServiceRestoration
}
