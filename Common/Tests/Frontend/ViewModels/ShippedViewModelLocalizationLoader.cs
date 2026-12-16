using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Models.Preferences;
using PasswordManagerLocal.Common.Frontend.Localization;
using PasswordManagerLocal.Common.Frontend.ViewModels;
using ReactiveUI;
using ReactiveUI.Primitives;
using PasswordManagerLocal.Common.Frontend.Abstractions.Localization;
using PasswordManagerLocal.Common.Frontend.ViewModels.Shell;

namespace PasswordManagerLocal.Common.Tests.Frontend.ViewModels;

internal sealed class ShippedViewModelLocalizationLoader : IFrontendLocalizationResourceLoader
{
    public ValueTask<Stream> OpenAsync(AppLanguage language, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult<Stream>(File.OpenRead(Path.Combine(AppContext.BaseDirectory,
            "Localization", language == AppLanguage.Hungarian ? "hu.json" : "en_us.json")));
}
