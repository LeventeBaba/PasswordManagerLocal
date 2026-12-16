using PasswordManagerLocal.Common.Core.Models.Preferences;
using PasswordManagerLocal.Common.Frontend.Localization;
using PasswordManagerLocal.Common.Frontend.Abstractions.Localization;

namespace PasswordManagerLocal.Common.Tests.Frontend.Information;

internal sealed class ShippedLocalizationLoader : IFrontendLocalizationResourceLoader
{
    public ValueTask<Stream> OpenAsync(AppLanguage language, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var fileName = language == AppLanguage.Hungarian ? "hu.json" : "en_us.json";
        return ValueTask.FromResult<Stream>(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Localization", fileName)));
    }
}
