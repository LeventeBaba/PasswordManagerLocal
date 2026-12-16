using PasswordManagerLocal.Common.Core.Models.Preferences;

namespace PasswordManagerLocal.Common.Core.Abstractions.Preferences;

public interface IApplicationPreferencesStore
{
    Task<ApplicationPreferences> ReadAsync(CancellationToken cancellationToken = default);


    Task WriteAsync(
        ApplicationPreferences preferences,
        CancellationToken cancellationToken = default);
}
