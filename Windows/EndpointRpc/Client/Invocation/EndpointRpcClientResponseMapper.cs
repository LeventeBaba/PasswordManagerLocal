using PasswordManagerLocal.Windows.EndpointRpc.Contracts;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Serialization;
using PasswordManagerLocal.Windows.EndpointRpc.Client.Exceptions;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Metadata;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses;

namespace PasswordManagerLocal.Windows.EndpointRpc.Client.Invocation;

internal static class EndpointRpcClientResponseMapper
{
    public static EndpointRpcTransportResponse RequireSuccess(EndpointRpcTransportResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        if (response.ResponseKind != EndpointRpcResponseKind.Failure)
            return response;

        throw new EndpointRpcRemoteException(
            response.Error ?? throw new EndpointRpcPayloadException(
                "The endpoint RPC failure response does not contain an error payload."));
    }
}
