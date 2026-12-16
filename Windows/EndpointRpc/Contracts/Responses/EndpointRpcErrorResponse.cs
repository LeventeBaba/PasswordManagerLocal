using PasswordManagerLocal.Common.Core.Models.Enrollment;
using PasswordManagerLocal.Common.Core.Models;

namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses;

public sealed record EndpointRpcErrorResponse(
    EndpointRpcErrorCode ErrorCode,
    EndpointFailureKind FailureKind,
    string SafeMessage,
    bool RequiresProcessRestart,
    EndpointMutationOutcome MutationOutcome,
    DeviceEnrollmentErrorCode? EnrollmentErrorCode = null);
