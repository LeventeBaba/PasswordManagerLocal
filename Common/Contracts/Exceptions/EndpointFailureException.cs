using PasswordManagerLocal.Common.Contracts.Models.Enrollment;
using PasswordManagerLocal.Common.Contracts.Models;

namespace PasswordManagerLocal.Common.Contracts.Exceptions;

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
