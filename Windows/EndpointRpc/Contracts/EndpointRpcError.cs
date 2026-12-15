using PasswordManagerLocal.Common.Contracts.Models.Enrollment;
using PasswordManagerLocal.Common.Contracts.Models;

namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts;

public sealed record EndpointRpcError(
    EndpointRpcErrorCode ErrorCode,
    EndpointFailureKind FailureKind,
    string SafeMessage,
    bool RequiresProcessRestart,
    EndpointMutationOutcome MutationOutcome,
    DeviceEnrollmentErrorCode? EnrollmentErrorCode = null);
