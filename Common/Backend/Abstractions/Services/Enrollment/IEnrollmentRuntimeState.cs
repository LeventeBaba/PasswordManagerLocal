namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Enrollment;

public interface IEnrollmentRuntimeState
{
    bool IsActive { get; }
    void Activate();


    void Deactivate();
}
