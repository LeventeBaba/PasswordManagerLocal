using PasswordManagerLocal.Common.Core.Models.Preferences;
using PasswordManagerLocal.Common.Frontend.Localization;

namespace PasswordManagerLocal.Common.Frontend.Abstractions.Localization;

public interface IFrontendLocalizationDiagnostics
{
    void ReportLoadFailure(
        AppLanguage language,
        FrontendLocalizationFailureKind failureKind,
        Type exceptionType);


    void ReportMissingKey(AppLanguage? language);
}
