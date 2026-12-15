namespace PasswordManagerLocal.Common.Frontend.Abstractions.Preferences;

public interface IApplicationPreferencesChangeNotifier
{
    Task NotifyLanguagePersistedAsync(CancellationToken cancellationToken = default);
}
