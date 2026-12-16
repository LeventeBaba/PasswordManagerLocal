using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Frontend.Localization;
using PasswordManagerLocal.Common.Frontend.Services.Preferences;
using PasswordManagerLocal.Common.Frontend.ViewModels;

namespace PasswordManagerLocal.Common.Tests.Frontend.Settings;

internal sealed class DraftEditorViewModel(UiPreferencesService preferences) :
    ViewModelBase(preferences)
{
    private string _draft = string.Empty;
    private string _searchText = string.Empty;
    private int _selection;

    public string Label => GetTranslation("Test_Label");

    public string Draft
    {
        get => _draft;
        set => _draft = value;
    }

    public string SearchText
    {
        get => _searchText;
        set => _searchText = value;
    }

    public int Selection
    {
        get => _selection;
        set => _selection = value;
    }

    public void ShowLocalizedStatus() => ShowLocalizedInformationMessage("Test_Label");


    protected override void OnLanguageChanged() =>
        RaisePropertiesChanged([nameof(Label)]);
}
