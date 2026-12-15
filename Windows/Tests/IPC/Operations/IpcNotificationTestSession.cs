using PasswordManagerLocal.Windows.Tests.IPC.Infrastructure;

namespace PasswordManagerLocal.Windows.Tests.IPC.ClientServer;

internal sealed class IpcNotificationTestSession : IAsyncDisposable
{
    private IpcNotificationTestSession(
        InMemoryIpcConnectionPair pair,
        WindowsIpcClient client,
        WindowsIpcServerConnectionSession server,
        WindowsIpcNotificationSessionRegistry registry,
        WindowsIpcControlClient controlClient,
        Task serverTask)
    {
        Pair = pair;
        Client = client;
        Server = server;
        Registry = registry;
        ControlClient = controlClient;
        ServerTask = serverTask;
    }

    public InMemoryIpcConnectionPair Pair { get; }
    public WindowsIpcClient Client { get; }
    public WindowsIpcServerConnectionSession Server { get; }
    public WindowsIpcNotificationSessionRegistry Registry { get; }
    public WindowsIpcControlClient ControlClient { get; }
    public Task ServerTask { get; }

    public static async Task<IpcNotificationTestSession> CreateAsync()
    {
        var pair = new InMemoryIpcConnectionPair();
        var serializer = new WindowsIpcSerializer();
        var validator = new WindowsIpcContractValidator();
        var coordinator = new SingleUiConnectionCoordinator();
        var registry = new WindowsIpcNotificationSessionRegistry();
        var dispatcher = new WindowsIpcRequestDispatcher(
            new IWindowsIpcRequestHandler[]
            {
                new PingWindowsIpcRequestHandler(),
                new RegisterUiConnectionWindowsIpcRequestHandler(coordinator),
                new SetChangeNotificationUserWindowsIpcRequestHandler(
                    new RegistryNotificationSelector(registry))
            },
            validator,
            new WindowsIpcOperationAuthorizer(coordinator));
        var capabilities = IpcCapabilities.Control | IpcCapabilities.ChangeNotifications;
        var server = new WindowsIpcServerConnectionSession(
            pair.Server,
            serializer,
            dispatcher,
            new WindowsIpcServerOptions(
                IpcPeerRole.Agent,
                new[] { IpcPeerRole.Ui },
                capabilities),
            uiConnectionCoordinator: coordinator,
            contractValidator: validator,
            notificationSessionRegistry: registry);
        var serverTask = server.RunAsync();
        var client = new WindowsIpcClient(
            pair.Client,
            serializer,
            new WindowsIpcClientOptions(
                IpcPeerRole.Ui,
                IpcPeerRole.Agent,
                capabilities,
                Environment.ProcessId,
                0,
                Guid.NewGuid(),
                requiredServerCapabilities: IpcCapabilities.ChangeNotifications),
            validator);
        await client.HandshakeAsync();
        return new IpcNotificationTestSession(
            pair,
            client,
            server,
            registry,
            new WindowsIpcControlClient(client, serializer, validator),
            serverTask);
    }


    public async ValueTask DisposeAsync()
    {
        try { await Client.DisposeAsync(); } catch { }
        try { await ServerTask; } catch { }
        try { await Server.DisposeAsync(); } catch { }
    }
}
