using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Metadata;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.LargeTransfer;

namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses;

public sealed record EndpointRpcTransportResponse(
    EndpointRpcResponseKind ResponseKind,
    byte[]? InlinePayload,
    EndpointLargeResultDescriptorResponse? LargeResult,
    EndpointRpcErrorResponse? Error)
{
    public static EndpointRpcTransportResponse Inline(byte[] payload) =>
        new(
            EndpointRpcResponseKind.InlineResult,
            payload ?? throw new ArgumentNullException(nameof(payload)),
            null,
            null);


    public static EndpointRpcTransportResponse Large(EndpointLargeResultDescriptorResponse descriptor) =>
        new(
            EndpointRpcResponseKind.LargeResult,
            null,
            descriptor ?? throw new ArgumentNullException(nameof(descriptor)),
            null);


    public static EndpointRpcTransportResponse Failure(EndpointRpcErrorResponse error) =>
        new(
            EndpointRpcResponseKind.Failure,
            null,
            null,
            error ?? throw new ArgumentNullException(nameof(error)));
}
