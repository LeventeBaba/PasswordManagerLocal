using PasswordManagerLocal.Common.Core.Models.Preferences;

namespace PasswordManagerLocal.Common.Frontend.Abstractions.Localization;

public interface IFrontendLocalizationResourceLoader
{
    ValueTask<Stream> OpenAsync(
        AppLanguage language,
        CancellationToken cancellationToken = default);
}
