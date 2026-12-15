namespace PasswordManagerLocal.Android.Runtime.BackgroundSync;

public sealed record AndroidBackgroundRestorationDecision(
    AndroidBackgroundRestorationAction Action,
    bool ShouldReadPersistedSetting,
    bool ShouldRequestServiceStart);
