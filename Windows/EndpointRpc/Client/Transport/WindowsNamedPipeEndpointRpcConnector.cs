using PasswordManagerLocal.Windows.IPC.Client;
using PasswordManagerLocal.Windows.IPC.Contracts;
using PasswordManagerLocal.Windows.IPC.Protocol;
using PasswordManagerLocal.Windows.IPC.Serialization;
using PasswordManagerLocal.Windows.IPC.Transport;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Serialization;
using PasswordManagerLocal.Windows.EndpointRpc.Client.Abstractions;

namespace PasswordManagerLocal.Windows.EndpointRpc.Client.Transport;

public sealed class WindowsNamedPipeEndpointRpcConnector : IEndpointRpcClientConnector
{
    public const int MaximumPendingEndpointRequests = 32;

    private readonly string _pipeName;
    private readonly WindowsUiIpcIdentity _identity;

    public WindowsNamedPipeEndpointRpcConnector(
        string pipeName,
        WindowsUiIpcIdentity identity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pipeName);
        _pipeName = pipeName;
        _identity = identity ?? throw new ArgumentNullException(nameof(identity));
    }




    public async Task<IEndpointRpcTransport> ConnectAsync(
        CancellationToken cancellationToken = default)
    {
        var pipeClient = new WindowsNamedPipeClient(
            _pipeName,
            new IpcFrameCodec());
        var connection = await pipeClient.ConnectAsync(cancellationToken);
        WindowsIpcClient? client = null;
        try
        {
            client = new WindowsIpcClient(
                connection,
                new WindowsIpcSerializer(),
                new WindowsIpcClientOptions(
                    IpcPeerRole.Ui,
                    IpcPeerRole.Agent,
                    IpcCapabilities.EndpointRpc,
                    _identity.ProcessId,
                    _identity.WindowsSessionId,
                    _identity.InstanceId,
                    MaximumPendingEndpointRequests,
                    requiredServerCapabilities: IpcCapabilities.EndpointRpc));
            await client.HandshakeAsync(cancellationToken);
            var readinessTransmission = await client.SendWithTransmissionStateAsync(
                IpcOperationId.EndpointSessionReady,
                cancellationToken: cancellationToken);
            var readinessResponse = readinessTransmission.Response;
            if (readinessResponse.PayloadKind == IpcResponsePayloadKind.Failure)
                throw new IpcRemoteException(readinessResponse.Error!, readinessTransmission.CorrelationId);
            if (readinessResponse.PayloadKind != IpcResponsePayloadKind.Success ||
                readinessResponse.Result is null)
            {
                throw new IpcProtocolException(
                    IpcProtocolErrorCode.InvalidEnvelope,
                    "The endpoint readiness response is invalid.");
            }
            var readiness = new WindowsIpcSerializer().Deserialize(
                readinessResponse.Result!,
                PasswordManagerLocal.Windows.IPC.Serialization.WindowsIpcJsonContext.Default.RequestAcceptedDto);
            if (!readiness.Accepted)
                throw new InvalidOperationException("The agent backend session is not ready.");
            return new WindowsEndpointRpcTransport(
                client,
                new EndpointRpcMessageCodec(new EndpointRpcSerializer()));
        }
        catch (Exception exception)
        {
            var connectionFailure = exception is IpcRemoteException remoteException
                ? EndpointRpcTransportErrorMapper.Map(remoteException.Error)
                : exception;
            Exception? disposalFailure = null;
            try
            {
                if (client is not null)
                    await client.DisposeAsync();
                else
                    await connection.DisposeAsync();
            }
            catch (Exception cleanupException)
            {
                disposalFailure = cleanupException;
            }

            if (disposalFailure is not null)
                throw new AggregateException(connectionFailure, disposalFailure);
            if (!ReferenceEquals(connectionFailure, exception))
                throw connectionFailure;
            throw;
        }
    }
}
