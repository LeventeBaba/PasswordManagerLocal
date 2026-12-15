using PasswordManagerLocal.Common.Contracts.Models.Preferences;

namespace PasswordManagerLocal.Windows.Agent.Localization;

public interface IAgentLocalizationResourceLoader
{
    Stream Open(AppLanguage language);
}
