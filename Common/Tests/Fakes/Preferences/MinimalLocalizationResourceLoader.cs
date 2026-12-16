using System.Text;
using PasswordManagerLocal.Common.Core.Models.Preferences;
using PasswordManagerLocal.Common.Frontend.Localization;
using PasswordManagerLocal.Common.Frontend.Abstractions.Localization;
using PasswordManagerLocal.Common.Frontend.Services.Preferences;
using PasswordManagerLocal.Common.Frontend.Theming;

namespace PasswordManagerLocal.Common.Tests.Fakes.Preferences;

internal sealed class MinimalLocalizationResourceLoader : IFrontendLocalizationResourceLoader
{
    public ValueTask<Stream> OpenAsync(
        AppLanguage language,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var text = language switch
        {
            AppLanguage.English => "English",
            AppLanguage.Hungarian => "Magyar",
            _ => throw new ArgumentOutOfRangeException(nameof(language), language, null)
        };
        return ValueTask.FromResult<Stream>(new MemoryStream(
            Encoding.UTF8.GetBytes($"{{\"Test_Label\":\"{text}\"}}"),
            writable: false));
    }
}
