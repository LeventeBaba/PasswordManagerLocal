using System.Text;
using PasswordManagerLocal.Common.Core.Models.Preferences;
using PasswordManagerLocal.Common.Frontend.Localization;
using PasswordManagerLocal.Common.Frontend.Abstractions.Localization;
using PasswordManagerLocal.Common.Frontend.Abstractions.Preferences;
using PasswordManagerLocal.Common.Frontend.Services.Preferences;
using PasswordManagerLocal.Common.Frontend.Theming;
using PasswordManagerLocal.Common.Core.Abstractions.Preferences;
using PasswordManagerLocal.Common.Tests.Fakes.Presentation;

namespace PasswordManagerLocal.Common.Tests.Fakes.Preferences;

public static class TestUiPreferencesFactory
{
    public static async Task<UiPreferencesService> CreateAsync(
        ApplicationPreferences? preferences = null,
        IApplicationPreferencesStore? store = null,
        IApplicationPreferencesChangeNotifier? notifier = null,
        IFrontendLocalizationResourceLoader? resourceLoader = null,
        AppThemeManager? themeManager = null,
        ISingleUserModePreferenceStore? singleUserModePreference = null)
    {
        var initial = preferences ?? (store is null
            ? CreateDefaultPreferences()
            : await store.ReadAsync());
        var resolvedStore = store ?? new InMemoryApplicationPreferencesStore(initial);
        return await UiPreferencesService.CreateAsync(
            resolvedStore,
            notifier,
            initialPreferences: initial,
            localizationResourceLoader: resourceLoader ?? new MinimalLocalizationResourceLoader(),
            themeManager: themeManager ?? TestAppThemeFactory.CreateManager(),
            singleUserModePreference: singleUserModePreference);
    }


    public static ApplicationPreferences CreateDefaultPreferences() =>
        new()
        {
            SchemaVersion = ApplicationPreferences.CurrentSchemaVersion,
            Language = AppLanguage.English,
            Theme = AppThemeId.Dark,
            InterfaceAnimationsEnabled = true
        };
}
