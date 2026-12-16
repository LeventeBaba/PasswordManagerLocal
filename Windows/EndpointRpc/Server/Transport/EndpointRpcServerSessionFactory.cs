using PasswordManagerLocal.Windows.EndpointRpc.Server.Abstractions;
using PasswordManagerLocal.Windows.EndpointRpc.Server.Authorization;
using PasswordManagerLocal.Windows.EndpointRpc.Server.Dispatch;
using PasswordManagerLocal.Windows.EndpointRpc.Server.LargeTransfer;
using PasswordManagerLocal.Windows.IPC.Protocol;
using PasswordManagerLocal.Windows.IPC.Serialization;
using PasswordManagerLocal.Windows.IPC.Server;
using PasswordManagerLocal.Windows.IPC.Transport;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Serialization;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Validation;

namespace PasswordManagerLocal.Windows.EndpointRpc.Server.Transport;

public sealed class EndpointRpcServerSessionFactory : IEndpointRpcServerSessionFactory
{
    public const int MaximumActiveEndpointRequests = 32;

    private readonly WindowsIpcServerConnectionSessionFactory _innerFactory;
    private readonly EndpointLargeResultTransferStore _largeResultTransferStore;
    private int _disposed;

    public EndpointRpcServerSessionFactory(
        IEndpointRpcEndpointAdapter endpointAdapter,
        EndpointRpcConnectionAuthorizer connectionAuthorizer,
        IEndpointRpcAdmissionPolicy admissionPolicy,
        IEndpointRpcSessionReadiness? sessionReadiness = null,
        IEnumerable<PasswordManagerLocal.Windows.IPC.Abstractions.Lifecycle.IWindowsIpcConnectionLifecycleObserver>? observers = null)
    {
        ArgumentNullException.ThrowIfNull(endpointAdapter);
        ArgumentNullException.ThrowIfNull(connectionAuthorizer);
        ArgumentNullException.ThrowIfNull(admissionPolicy);

        var serializer = new EndpointRpcSerializer();
        var validator = new EndpointRpcContractValidator();
        var codec = new EndpointRpcMessageCodec(serializer);
        var errorMapper = new EndpointRpcBackendErrorMapper();
        _largeResultTransferStore = new EndpointLargeResultTransferStore();
        var dispatcher = new EndpointRpcDispatcher(
            endpointAdapter,
            serializer,
            validator,
            errorMapper,
            _largeResultTransferStore,
            endpointAdapter as IEndpointRpcRestartRequirementHandler);
        var requestHandler = new EndpointRpcWindowsIpcRequestHandler(
            dispatcher,
            codec,
            validator,
            serializer,
            _largeResultTransferStore,
            errorMapper,
            admissionPolicy);
        var readiness = sessionReadiness ?? endpointAdapter as IEndpointRpcSessionReadiness
            ?? throw new ArgumentException("The endpoint adapter must provide session readiness.", nameof(endpointAdapter));
        var ipcDispatcher = new WindowsIpcRequestDispatcher(
            [requestHandler, new EndpointSessionReadyWindowsIpcRequestHandler(readiness, admissionPolicy)],
            new WindowsIpcContractValidator(),
            new EndpointRpcOperationAuthorizer(connectionAuthorizer, admissionPolicy));
        var options = new WindowsIpcServerOptions(
            IpcPeerRole.Agent,
            [IpcPeerRole.Ui],
            IpcCapabilities.EndpointRpc,
            MaximumActiveEndpointRequests,
            managesUiRegistration: false,
            requiredClientCapabilities: IpcCapabilities.EndpointRpc);

        _innerFactory = new WindowsIpcServerConnectionSessionFactory(
            new WindowsIpcSerializer(),
            ipcDispatcher,
            options,
            observers: [connectionAuthorizer, .. (observers ?? Array.Empty<PasswordManagerLocal.Windows.IPC.Abstractions.Lifecycle.IWindowsIpcConnectionLifecycleObserver>()), _largeResultTransferStore],
            uiCoordinator: null,
            contractValidator: new WindowsIpcContractValidator(),
            handshakeAuthorizer: connectionAuthorizer);
    }




    public IWindowsIpcServerSession Create(IWindowsIpcConnection connection)
    {
        if (Volatile.Read(ref _disposed) != 0)
            throw new ObjectDisposedException(nameof(EndpointRpcServerSessionFactory));
        return _innerFactory.Create(connection);
    }


    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        await _largeResultTransferStore.DisposeAsync();
        GC.SuppressFinalize(this);
    }
}
