namespace PasswordManagerLocal.Common.Core.Abstractions.Preferences;

public interface IApplicationPreferencesDiagnostics
{
    void ReportFailure(string operation, Exception exception);
}
