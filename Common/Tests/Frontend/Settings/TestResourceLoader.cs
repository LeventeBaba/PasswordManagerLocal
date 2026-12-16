using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Models.Preferences;
using PasswordManagerLocal.Common.Frontend.Localization;
using PasswordManagerLocal.Common.Frontend.Abstractions.Localization;
using PasswordManagerLocal.Common.Frontend.Services.Preferences;
using PasswordManagerLocal.Common.Frontend.ViewModels;

namespace PasswordManagerLocal.Common.Tests.Frontend.Settings;

internal sealed class TestResourceLoader : IFrontendLocalizationResourceLoader
{
    public ValueTask<Stream> OpenAsync(
        AppLanguage language,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var value = language switch
        {
            AppLanguage.English => "English",
            AppLanguage.Hungarian => "Magyar",
            _ => throw new ArgumentOutOfRangeException(nameof(language), language, null)
        };
        return ValueTask.FromResult<Stream>(new MemoryStream(
            Encoding.UTF8.GetBytes($"{{\"Test_Label\":\"{value}\"}}"),
            writable: false));
    }
}
