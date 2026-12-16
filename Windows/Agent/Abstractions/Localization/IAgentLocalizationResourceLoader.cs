using PasswordManagerLocal.Common.Core.Models.Preferences;

namespace PasswordManagerLocal.Windows.Agent.Abstractions.Localization;

public interface IAgentLocalizationResourceLoader
{
    Stream Open(AppLanguage language);
}
