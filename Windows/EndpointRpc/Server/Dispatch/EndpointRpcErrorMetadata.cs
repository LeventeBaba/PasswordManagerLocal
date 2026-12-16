using PasswordManagerLocal.Common.Core.Models;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts;

namespace PasswordManagerLocal.Windows.EndpointRpc.Server.Dispatch;

internal sealed record EndpointRpcErrorMetadata(
    EndpointRpcErrorCode Code,
    EndpointFailureKind FailureKind,
    string Message,
    bool RequiresRestart,
    DeviceEnrollmentErrorCode? EnrollmentErrorCode);
