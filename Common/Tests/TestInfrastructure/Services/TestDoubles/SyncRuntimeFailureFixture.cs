using PasswordManagerLocal.Common.Backend.Internal.Enrollment;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Sync.Discovery;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Internal.Revocation;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;
using PasswordManagerLocal.Common.Tests.Fakes.Devices;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Control;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Runtime;

namespace PasswordManagerLocal.Common.Tests.TestInfrastructure.Services.TestDoubles;

internal sealed class SyncRuntimeFailureFixture : IDisposable
{
    public FakeSyncRuntimeEligibilityService Eligibility { get; } = new();
    public FakeDeviceIdentityService Identity { get; } = new() { IsSyncOn = false };
    public RevocationDeliveryActivity Activity { get; } = new();
    public FakeRevocationDeliveryService Delivery { get; } = new();
    public FaultingControlledSyncService[] Services { get; } = Enumerable.Range(0, 4).Select(index => new FaultingControlledSyncService(index * 10)).ToArray();
    public SyncRuntimeService Runtime { get; }
    private readonly ServiceProvider _provider;
    public SyncRuntimeFailureFixture(IPassiveSyncRuntime? passive = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ISyncRuntimeEligibilityService>(Eligibility);
        services.AddSingleton<IRevocationDeliveryActivity>(Activity);
        services.AddSingleton<IRevocationDeliveryService>(Delivery);
        _provider = services.BuildServiceProvider();
        Runtime = new SyncRuntimeService(_provider.GetRequiredService<IServiceScopeFactory>(), Identity,
            new EnrollmentRuntimeState(), new FakeSyncDeviceIdentityService(), new DiscoveredDeviceEndpointRegistry(),
            new FakeDeviceSyncTaskService(), Services, passive: passive);
    }




    public void Dispose() => _provider.Dispose();
}
