using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Metadata;

namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests;

public sealed record EndpointRpcDecodedRequest(
    EndpointRpcRequestKind RequestKind,
    EndpointOperationId? OperationId,
    byte[] Payload);
