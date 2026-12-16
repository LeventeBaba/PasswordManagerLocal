using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Enrollment;
namespace PasswordManagerLocal.Common.Backend.Internal.Enrollment;

public sealed class EnrollmentRuntimeState : IEnrollmentRuntimeState
{
    private int _active;

    public bool IsActive => Volatile.Read(ref _active) != 0;

    public void Activate() => Interlocked.Exchange(ref _active, 1);


    public void Deactivate() => Interlocked.Exchange(ref _active, 0);
}
