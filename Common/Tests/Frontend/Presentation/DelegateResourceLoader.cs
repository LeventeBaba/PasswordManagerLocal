using System.Text;
using System.Text.Json;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Models.Preferences;
using PasswordManagerLocal.Common.Frontend.Localization;
using PasswordManagerLocal.Common.Frontend.Abstractions.Localization;

namespace PasswordManagerLocal.Common.Tests.Frontend.Presentation;

internal sealed class DelegateResourceLoader(
    Func<AppLanguage, CancellationToken, ValueTask<Stream>> open) :
    IFrontendLocalizationResourceLoader
{
    public Func<AppLanguage, CancellationToken, ValueTask<Stream>> Open { get; set; } = open;

    public ValueTask<Stream> OpenAsync(
        AppLanguage language,
        CancellationToken cancellationToken = default) =>
        Open(language, cancellationToken);
}
