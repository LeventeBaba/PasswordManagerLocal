namespace PasswordManagerLocal.Windows.EndpointRpc.Client.Abstractions;

public interface IEndpointRpcClientConnector
{
    Task<IEndpointRpcTransport> ConnectAsync(CancellationToken cancellationToken = default);
}
