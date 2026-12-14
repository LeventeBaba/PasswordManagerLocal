namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Enrollment;

public interface IDeviceEnrollmentAvailability
{
    bool IsEnrollmentAllowed { get; }
}
