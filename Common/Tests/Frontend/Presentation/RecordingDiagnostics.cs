using System.Text;
using System.Text.Json;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Models.Preferences;
using PasswordManagerLocal.Common.Frontend.Localization;
using PasswordManagerLocal.Common.Frontend.Abstractions.Localization;

namespace PasswordManagerLocal.Common.Tests.Frontend.Presentation;

internal sealed class RecordingDiagnostics : IFrontendLocalizationDiagnostics
{
    public int MissingKeyCount { get; private set; }
    public AppLanguage? LastMissingLanguage { get; private set; }

    public void ReportLoadFailure(
        AppLanguage language,
        FrontendLocalizationFailureKind failureKind,
        Type exceptionType)
    {
    }


    public void ReportMissingKey(AppLanguage? language)
    {
        MissingKeyCount++;
        LastMissingLanguage = language;
    }
}
