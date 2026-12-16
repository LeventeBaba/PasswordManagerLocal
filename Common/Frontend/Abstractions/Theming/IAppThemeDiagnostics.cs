using PasswordManagerLocal.Common.Frontend.Theming;

namespace PasswordManagerLocal.Common.Frontend.Abstractions.Theming;

public interface IAppThemeDiagnostics
{
    void ReportFailure(
        AppThemeId theme,
        AppThemeFailureKind failureKind,
        Type exceptionType);
}
