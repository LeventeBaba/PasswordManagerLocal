using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Abstractions.Sync.Discovery;
using PasswordManagerLocal.Common.Backend.Abstractions.Sync.Presence;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Sync.Discovery;
using PasswordManagerLocal.Common.Backend.Services.Devices;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Delivery;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Security.Cryptography;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

internal sealed record DevicePresenceProbeFixture(
    DevicePresenceProbeService Service,
    IDiscoveredDeviceEndpointRegistry Endpoints,
    IDevicePresenceRegistry Presence,
    FakeSyncTransportClientService Transport,
    Device Device,
    DiscoveredDeviceEndpoint Endpoint,
    ServiceProvider RouteProvider) : IDisposable
{
    public void Dispose()
    {
        Service.Dispose();
        RouteProvider.Dispose();
    }
}
