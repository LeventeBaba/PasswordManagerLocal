using PasswordManagerLocal.Windows.EndpointRpc.Contracts;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses;

namespace PasswordManagerLocal.Windows.EndpointRpc.Client.Abstractions;

public interface IEndpointRpcTransport : IAsyncDisposable
{
    bool IsConnected { get; }
    Task Completion { get; }

    Task<EndpointRpcTransportResponse> SendAsync(
        EndpointOperationId operationId,
        byte[] requestPayload,
        bool isMutatingOperation,
        CancellationToken cancellationToken = default);


    Task<byte[]> GetLargeResultChunkAsync(
        byte[] requestPayload,
        CancellationToken cancellationToken = default);


    Task ReleaseLargeResultAsync(
        byte[] requestPayload,
        CancellationToken cancellationToken = default);
}
