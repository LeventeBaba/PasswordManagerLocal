namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Enrollment;

public interface IDeviceEnrollmentLifecycleCoordinator
{
    void OpenInteractiveAdmission();


    Task CloseInteractiveAdmissionAsync(CancellationToken cancellationToken = default);
}
