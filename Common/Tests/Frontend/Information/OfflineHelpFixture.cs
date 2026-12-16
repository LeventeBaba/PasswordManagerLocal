using System.Reflection;
using PasswordManagerLocal.Common.Core.Abstractions.Endpoints;
using PasswordManagerLocal.Common.Frontend.Localization;
using PasswordManagerLocal.Common.Frontend.Abstractions.Localization;
using PasswordManagerLocal.Common.Frontend.Services.Preferences;
using PasswordManagerLocal.Common.Frontend.ViewModels.Shell;
using PasswordManagerLocal.Common.Frontend.ViewModels;
using PasswordManagerLocal.Common.Tests.Fakes.BackgroundSync;
using PasswordManagerLocal.Common.Tests.Fakes.Preferences;

namespace PasswordManagerLocal.Common.Tests.Frontend.Information;

internal sealed class OfflineHelpFixture : IAsyncDisposable
{
    private readonly OfflineHelpRuntime _runtime = new();
    private readonly RejectingHelpEndpoints _endpoints;

    private OfflineHelpFixture(UiPreferencesService preferences)
    {
        Preferences = preferences;
        var endpoints = DispatchProxy.Create<IEndpoints, RejectingHelpEndpoints>();
        _endpoints = (RejectingHelpEndpoints)(object)endpoints;
        Shell = new MainViewModel(endpoints, _runtime, new FakeBackgroundSyncSettingsClient(), preferences);
    }

    public UiPreferencesService Preferences { get; }
    public MainViewModel Shell { get; }
    public int EndpointCalls => _endpoints.Calls;

    public static async Task<OfflineHelpFixture> CreateAsync(IFrontendLocalizationResourceLoader? resourceLoader = null)
    {
        var preferences = await TestUiPreferencesFactory.CreateAsync(resourceLoader: resourceLoader);
        try
        {
            return new OfflineHelpFixture(preferences);
        }
        catch
        {
            await preferences.DisposeAsync();
            throw;
        }
    }


    public async ValueTask DisposeAsync()
    {
        try
        {
            Shell.Dispose();
        }
        finally
        {
            await _runtime.DisposeAsync();
            await Preferences.DisposeAsync();
        }
    }
}
