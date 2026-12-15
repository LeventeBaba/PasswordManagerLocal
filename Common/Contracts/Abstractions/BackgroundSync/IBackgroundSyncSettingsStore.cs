using PasswordManagerLocal.Common.Contracts.Models.BackgroundSync;


namespace PasswordManagerLocal.Common.Contracts.Abstractions.BackgroundSync;

public interface IBackgroundSyncSettingsStore
{
    Task<BackgroundSyncSettings> ReadAsync(CancellationToken cancellationToken = default);


    Task WriteAsync(
        BackgroundSyncSettings settings,
        CancellationToken cancellationToken = default);
}
