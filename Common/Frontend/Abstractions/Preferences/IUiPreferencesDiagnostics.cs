using PasswordManagerLocal.Common.Frontend.Services.Preferences;

namespace PasswordManagerLocal.Common.Frontend.Abstractions.Preferences;

public interface IUiPreferencesDiagnostics
{
    void ReportFailure(
        UiPreferenceKind preference,
        UiPreferenceFailureStage stage,
        Type exceptionType);
}
