using PasswordManagerLocal.Common.Contracts.Models.Preferences;

namespace PasswordManagerLocal.Windows.Agent.Localization;

internal sealed record AgentLocalizationSnapshot(
    AppLanguage Language,
    IReadOnlyDictionary<string, string> Translations);
