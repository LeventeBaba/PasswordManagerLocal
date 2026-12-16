using ReactiveUI;

namespace PasswordManagerLocal.Common.Frontend.ViewModels.Pages.Passwords;

public sealed class PasswordColorOptionViewModel : ReactiveObject
{
    private string _displayName;
    private string _hexValue;

    public PasswordColorOptionViewModel(string key, string displayName, string hexValue, bool isManageColorsOption = false)
    {
        Key = key;
        IsManageColorsOption = isManageColorsOption;
        IsRegularColorOption = !isManageColorsOption;
        _displayName = displayName;
        _hexValue = hexValue;
    }

    public string Key { get; }

    public bool IsManageColorsOption { get; }

    public bool IsRegularColorOption { get; }

    public string DisplayName
    {
        get => _displayName;
        private set => this.RaiseAndSetIfChanged(ref _displayName, value);
    }

    public string HexValue
    {
        get => _hexValue;
        private set => this.RaiseAndSetIfChanged(ref _hexValue, value);
    }

    public void Update(string displayName, string hexValue)
    {
        DisplayName = displayName;
        HexValue = hexValue;
    }
}
