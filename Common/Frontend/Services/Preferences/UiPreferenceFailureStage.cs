namespace PasswordManagerLocal.Common.Frontend.Services.Preferences;

public enum UiPreferenceFailureStage
{
    LoadLocalization,
    Persist,
    RollbackPersistence,
    NotifyAgent,
    Observer
}
