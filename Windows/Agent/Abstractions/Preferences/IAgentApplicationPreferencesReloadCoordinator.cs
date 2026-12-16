namespace PasswordManagerLocal.Windows.Agent.Abstractions.Preferences;

public interface IAgentApplicationPreferencesReloadCoordinator : IAsyncDisposable
{
    Task<bool> ReloadAsync(CancellationToken cancellationToken = default);
}
