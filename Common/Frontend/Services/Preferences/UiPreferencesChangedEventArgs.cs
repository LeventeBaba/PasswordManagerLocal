using PasswordManagerLocal.Common.Frontend.Localization;

namespace PasswordManagerLocal.Common.Frontend.Services.Preferences;

public sealed class UiPreferencesChangedEventArgs : EventArgs
{
    public UiPreferencesChangedEventArgs(
        bool languageChanged,
        bool themeChanged,
        AppLanguage language,
        AppThemeId theme)
        : this(languageChanged, themeChanged, false, language, theme)
    {
    }

    public UiPreferencesChangedEventArgs(
        bool languageChanged,
        bool themeChanged,
        bool interfaceAnimationsChanged,
        AppLanguage language,
        AppThemeId theme,
        bool singleUserModeChanged = false)
    {
        SingleUserModeChanged = singleUserModeChanged;
        LanguageChanged = languageChanged;
        ThemeChanged = themeChanged;
        InterfaceAnimationsChanged = interfaceAnimationsChanged;
        Language = language;
        Theme = theme;
    }

    public bool LanguageChanged { get; }

    public bool ThemeChanged { get; }

    public bool InterfaceAnimationsChanged { get; }

    public bool SingleUserModeChanged { get; }

    public AppLanguage Language { get; }

    public AppThemeId Theme { get; }
}
