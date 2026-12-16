using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Frontend.Services.Preferences;
using PasswordManagerLocal.Common.Frontend.Theming;
using PasswordManagerLocal.Common.Frontend.ViewModels;

namespace PasswordManagerLocal.Common.Tests.Frontend.Settings;

internal sealed class ThemeAwareDraftViewModel(UiPreferencesService preferences) :
    ViewModelBase(preferences)
{
    public string Draft { get; set; } = string.Empty;
    public string SearchText { get; set; } = string.Empty;
    public int Selection { get; set; }
    public int NavigationIndex { get; set; }
    public bool IsDialogOpen { get; set; }
    public string EnrollmentCode { get; set; } = string.Empty;
    public int ThemeChangeCount { get; private set; }

    protected override void OnThemeChanged() => ThemeChangeCount++;
}
