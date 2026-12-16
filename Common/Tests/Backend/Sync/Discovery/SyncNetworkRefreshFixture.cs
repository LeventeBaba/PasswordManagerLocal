using PasswordManagerLocal.Common.Backend.Internal.Enrollment;
using Microsoft.Extensions.DependencyInjection;
using PasswordManagerLocal.Common.Backend.Services.Hosted;
using PasswordManagerLocal.Common.Backend.Sync.Discovery;
using PasswordManagerLocal.Common.Backend.Sync.Tcp;
using PasswordManagerLocal.Common.Tests.Fakes.Devices;
using PasswordManagerLocal.Common.Tests.Fakes.Discovery;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Runtime;

namespace PasswordManagerLocal.Common.Tests.Backend.Sync.Discovery;

internal sealed class SyncNetworkRefreshFixture : IAsyncDisposable
{
    private readonly ServiceProvider _services;
    private readonly TcpSyncServerHostedService _tcp;
    private readonly LocalDiscoveryHostedService _discovery;

    public SyncNetworkRefreshHostedService Service { get; }

    public SyncNetworkRefreshFixture(
        FakeBackendExecutionProfileProvider profiles,
        FakeLocalNetworkAddressService networkAddresses,
        FakeDeviceSyncTaskService? syncTasks = null,
        FakeLocalDiscoveryTransport? transport = null)
    {
        var identity = new FakeDeviceIdentityService { IsSyncOn = true };
        var enrollmentState = new EnrollmentRuntimeState();
        var registry = new DiscoveredDeviceEndpointRegistry();
        syncTasks ??= new FakeDeviceSyncTaskService();
        transport ??= new FakeLocalDiscoveryTransport();
        _services = new ServiceCollection().BuildServiceProvider();
        _tcp = new TcpSyncServerHostedService(identity, new SyncPeerProtocolHandler(_services), enrollmentState);
        _discovery = new LocalDiscoveryHostedService(
            identity,
            new FakeSyncDeviceIdentityService(),
            registry,
            syncTasks,
            enrollmentState,
            networkAddresses,
            transport,
            new FakeLocalDiscoveryNetworkLease(),
            profiles);
        Service = new SyncNetworkRefreshHostedService(
            identity, enrollmentState, registry, syncTasks, networkAddresses, _tcp, _discovery, profiles);
    }




    public Task StartDiscoveryAsync() => _discovery.StartAsync(CancellationToken.None);


    public async ValueTask DisposeAsync()
    {
        try
        {
            Service.Dispose();
            await _tcp.StopPassiveAsync(CancellationToken.None);
        }
        finally
        {
            _discovery.Dispose();
            await _services.DisposeAsync();
        }
    }
}
