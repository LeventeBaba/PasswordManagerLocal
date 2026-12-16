using PasswordManagerLocal.Common.Core.Models.Preferences;

namespace PasswordManagerLocal.Windows.Agent.Abstractions.Localization;

public interface IAgentLocalizer
{
    AppLanguage CurrentLanguage { get; }
    string GetString(string key);
}
