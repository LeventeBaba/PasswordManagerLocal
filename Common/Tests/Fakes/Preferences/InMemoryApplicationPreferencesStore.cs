using PasswordManagerLocal.Common.Core.Models.Preferences;
using PasswordManagerLocal.Common.Core.Abstractions.Preferences;

namespace PasswordManagerLocal.Common.Tests.Fakes.Preferences;

public sealed class InMemoryApplicationPreferencesStore : IApplicationPreferencesStore
{
    private ApplicationPreferences _preferences;

    public InMemoryApplicationPreferencesStore(ApplicationPreferences preferences)
    {
        _preferences = preferences ?? throw new ArgumentNullException(nameof(preferences));
    }

    public int WriteCount { get; private set; }

    public Task<ApplicationPreferences> ReadAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_preferences);
    }


    public Task WriteAsync(
        ApplicationPreferences preferences,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        cancellationToken.ThrowIfCancellationRequested();
        _preferences = preferences;
        WriteCount++;
        return Task.CompletedTask;
    }
}
