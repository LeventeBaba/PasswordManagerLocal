using PasswordManagerLocal.Common.Contracts.Models.BackgroundSync;

namespace PasswordManagerLocal.Common.Contracts.Abstractions.BackgroundSync;

public interface IBackgroundSyncSettingsClient
{
    Task<BackgroundSyncClientState> GetStateAsync(
        CancellationToken cancellationToken = default);


    Task<BackgroundSyncChangeResult> SetEnabledAsync(
        bool isEnabled,
        CancellationToken cancellationToken = default);
}
