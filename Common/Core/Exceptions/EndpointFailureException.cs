using PasswordManagerLocal.Common.Core.Models.Enrollment;
using PasswordManagerLocal.Common.Core.Models;

namespace PasswordManagerLocal.Common.Core.Exceptions;

public sealed class EndpointFailureException : Exception
{
    public EndpointFailureException(
        EndpointFailureKind failureKind,
        DeviceEnrollmentErrorCode? enrollmentErrorCode,
        Exception innerException)
        : base("The endpoint operation failed.", innerException)
    {
        FailureKind = failureKind;
        EnrollmentErrorCode = enrollmentErrorCode;
    }

    public EndpointFailureKind FailureKind { get; }
    public DeviceEnrollmentErrorCode? EnrollmentErrorCode { get; }
}
