namespace PasswordManagerLocal.Common.Frontend.Services.Preferences;

public sealed class UiPreferenceUpdateCompletedEventArgs(
    UiPreferenceUpdateResult result) : EventArgs
{
    public UiPreferenceUpdateResult Result { get; } = result;
}
