using PasswordManagerLocal.Windows.EndpointRpc.Contracts;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.LargeTransfer;

namespace PasswordManagerLocal.Windows.EndpointRpc.Server.Dispatch;

public sealed record EndpointRpcDispatchResult(
    byte[]? Result,
    EndpointLargeResultDescriptorResponse? LargeResult,
    EndpointRpcErrorResponse? Error)
{
    public bool IsSuccess => Error is null;
    public bool IsLargeResult => LargeResult is not null;

    public static EndpointRpcDispatchResult Success(byte[] result) =>
        new(result ?? throw new ArgumentNullException(nameof(result)), null, null);


    public static EndpointRpcDispatchResult Large(EndpointLargeResultDescriptorResponse descriptor) =>
        new(null, descriptor ?? throw new ArgumentNullException(nameof(descriptor)), null);


    public static EndpointRpcDispatchResult Failure(EndpointRpcErrorResponse error) =>
        new(null, null, error ?? throw new ArgumentNullException(nameof(error)));
}
