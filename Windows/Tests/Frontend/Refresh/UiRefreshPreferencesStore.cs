using PasswordManagerLocal.Common.Core.Abstractions.Preferences;
using PasswordManagerLocal.Common.Core.Models.Preferences;

namespace PasswordManagerLocal.Windows.Tests.EndpointRpc.Frontend;

internal sealed class UiRefreshPreferencesStore : IApplicationPreferencesStore
{
    private ApplicationPreferences _value = new()
    { Language = AppLanguage.English, Theme = AppThemeId.Dark, InterfaceAnimationsEnabled = false };
    public Task<ApplicationPreferences> ReadAsync(CancellationToken token = default) => Task.FromResult(_value);


    public Task WriteAsync(ApplicationPreferences value, CancellationToken token = default)
    { _value = value; return Task.CompletedTask; }
}
