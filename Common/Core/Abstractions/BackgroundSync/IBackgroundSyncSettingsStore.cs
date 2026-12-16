using PasswordManagerLocal.Common.Core.Models.BackgroundSync;


namespace PasswordManagerLocal.Common.Core.Abstractions.BackgroundSync;

public interface IBackgroundSyncSettingsStore
{
    Task<BackgroundSyncSettings> ReadAsync(CancellationToken cancellationToken = default);


    Task WriteAsync(
        BackgroundSyncSettings settings,
        CancellationToken cancellationToken = default);
}
