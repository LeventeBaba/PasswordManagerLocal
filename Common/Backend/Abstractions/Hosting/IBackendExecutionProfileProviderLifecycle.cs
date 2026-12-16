namespace PasswordManagerLocal.Common.Backend.Abstractions.Hosting;

internal interface IBackendExecutionProfileProviderLifecycle
{
    void InitializeCurrent();


    void OpenEnrollmentAdmission();


    void CloseEnrollmentAdmission();


    void StopPublishing();
}
