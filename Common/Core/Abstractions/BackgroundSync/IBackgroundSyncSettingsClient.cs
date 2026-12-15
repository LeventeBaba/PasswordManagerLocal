using PasswordManagerLocal.Common.Core.Models.BackgroundSync;

namespace PasswordManagerLocal.Common.Core.Abstractions.BackgroundSync;

public interface IBackgroundSyncSettingsClient
{
    Task<BackgroundSyncClientState> GetStateAsync(
        CancellationToken cancellationToken = default);


    Task<BackgroundSyncChangeResult> SetEnabledAsync(
        bool isEnabled,
        CancellationToken cancellationToken = default);
}
