using PasswordManagerLocal.Common.Backend.Abstractions.Services.Enrollment;
using PasswordManagerLocal.Common.Backend.Models.Runtime;

namespace PasswordManagerLocal.Common.Backend.Abstractions.Services;

public interface IBackendExecutionProfileProvider : IDeviceEnrollmentAvailability
{
    BackendExecutionProfile? Current { get; }
    bool IsInteractive { get; }
    event EventHandler? ProfileChanged;
}
