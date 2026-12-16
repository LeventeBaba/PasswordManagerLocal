using PasswordManagerLocal.Common.Backend.Internal.Enrollment;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Services;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Tests.Fakes.Devices;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Runtime;

using MSTestAssert = Microsoft.VisualStudio.TestTools.UnitTesting.Assert;
using PasswordManagerLocal.Common.Backend.Sync.Discovery;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Models.Runtime;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;

namespace PasswordManagerLocal.Common.Tests.Backend.Services.Runtime;

[TestClass]
public sealed class SyncRuntimeServiceTests
{
    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task RefreshSyncEnabled_WhenAnEligiblePairExists_EnablesIdentityAndStartsInOrder()
    {
        var calls = new List<string>();
        var localUsers = new FakeLocalUserDeviceRepository();
        await localUsers.AddAsync(new LocalUserDevice
        {
            UserId = Guid.NewGuid(),
            LocalDeviceIdentityId = Guid.NewGuid(),
            IsSyncOn = true
        });
        var identity = new FakeDeviceIdentityService { IsSyncOn = false };
        var service = CreateService(localUsers, identity, calls, out _, out _, out _);

        await service.RefreshSyncEnabledAsync();

        Assert.IsTrue(identity.IsSyncOn);
        Assert.AreEqual(1, identity.SetSyncOnCalls);
        Assert.AreEqual(SyncRuntimeState.Running, service.Snapshot.State);
        CollectionAssert.AreEqual(new[] { "start:early", "start:late" }, calls);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task RefreshSyncEnabled_WhenNoUserIsEnabled_StopsInReverseAndClearsRuntimeCaches()
    {
        var calls = new List<string>();
        var localUsers = new FakeLocalUserDeviceRepository();
        var identity = new FakeDeviceIdentityService { IsSyncOn = true };
        var service = CreateService(localUsers, identity, calls, out var syncIdentities, out var endpoints, out var tasks);
        var device = new Device
        {
            Id = Guid.NewGuid(),
            PublicKey = [1],
            SignPublicKey = [2],
            TlsCertFingerprint = "AABB",
            IsTrusted = true
        };
        syncIdentities.TryAdd(device);
        endpoints.AddOrUpdate(new DiscoveredDeviceEndpoint { Host = "host", Port = 26688, TlsCertFingerprint = "AABB" });

        await service.RefreshSyncEnabledAsync();

        Assert.IsFalse(identity.IsSyncOn);
        Assert.AreEqual(1, identity.SetSyncOnCalls);
        Assert.AreEqual(1, tasks.StopAllCalls);
        Assert.IsTrue(syncIdentities.IsEmpty());
        Assert.IsFalse(endpoints.TryGetByFingerprint("AABB", out _));
        Assert.AreEqual(SyncRuntimeState.Disabled, service.Snapshot.State);
        CollectionAssert.AreEqual(new[] { "stop:late", "stop:early" }, calls);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task EnrollmentOnlyMode_StartsWhileSyncIsDisabled_ThenStops()
    {
        var calls = new List<string>();
        var identity = new FakeDeviceIdentityService { IsSyncOn = false };
        var service = CreateService(new FakeLocalUserDeviceRepository(), identity, calls, out _, out _, out var tasks);

        await service.BeginEnrollmentOnlyAsync();
        await service.EndEnrollmentOnlyAsync();

        CollectionAssert.AreEqual(
            new[] { "start:early", "start:late", "stop:late", "stop:early" },
            calls);
        Assert.AreEqual(1, tasks.StopAllCalls);
        Assert.IsFalse(identity.IsSyncOn);
        Assert.AreEqual(SyncRuntimeState.Disabled, service.Snapshot.State);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task Start_WhenNeitherSyncNorEnrollmentIsEnabled_DoesNotStartServices()
    {
        var calls = new List<string>();
        var identity = new FakeDeviceIdentityService { IsSyncOn = false };
        var service = CreateService(new FakeLocalUserDeviceRepository(), identity, calls, out _, out _, out _);

        Assert.AreEqual(SyncRuntimeState.Starting, service.Snapshot.State);
        await service.StartAsync();

        Assert.HasCount(0, calls);
        Assert.AreEqual(SyncRuntimeState.Disabled, service.Snapshot.State);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task Start_WhenControlledServiceFails_StopsControlledServicesInReverseOrder()
    {
        var calls = new List<string>();
        var localUsers = new FakeLocalUserDeviceRepository();
        var services = new ServiceCollection();
        services.AddSingleton<ILocalUserDeviceRepository>(localUsers);
        services.AddSingleton<ISyncRuntimeEligibilityService>(new FakeSyncRuntimeEligibilityService
        {
            Result = new(SyncRuntimeEligibilityReason.Eligible)
        });
        using var provider = services.BuildServiceProvider();
        var identity = new FakeDeviceIdentityService { IsSyncOn = true };
        var syncIdentities = new FakeSyncDeviceIdentityService();
        var endpoints = new DiscoveredDeviceEndpointRegistry();
        var tasks = new FakeDeviceSyncTaskService();
        ISyncControlledHostedService[] controlledServices =
        [
            new FakeControlledHostedService("early", 10, calls),
            new FakeControlledHostedService("failing", 20, calls, throwOnStart: true)
        ];
        var service = new SyncRuntimeService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            identity,
            new EnrollmentRuntimeState(),
            syncIdentities,
            endpoints,
            tasks,
            controlledServices);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.StartAsync());

        CollectionAssert.AreEqual(
            new[] { "start:early", "start:failing", "stop:failing", "stop:early" },
            calls);
        Assert.AreEqual(1, tasks.StopAllCalls);
        Assert.AreEqual(SyncRuntimeState.Degraded, service.Snapshot.State);
    }


    private static SyncRuntimeService CreateService(
        FakeLocalUserDeviceRepository localUsers,
        FakeDeviceIdentityService identity,
        List<string> calls,
        out FakeSyncDeviceIdentityService syncIdentities,
        out DiscoveredDeviceEndpointRegistry endpoints,
        out FakeDeviceSyncTaskService tasks)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILocalUserDeviceRepository>(localUsers);
        services.AddSingleton<ISyncRuntimeEligibilityService>(new FakeSyncRuntimeEligibilityService
        {
            Handler = async ct => new(await localUsers.AnySyncOnAsync(ct)
                ? SyncRuntimeEligibilityReason.Eligible : SyncRuntimeEligibilityReason.NoLocalProfiles)
        });
        var provider = services.BuildServiceProvider();
        syncIdentities = new FakeSyncDeviceIdentityService();
        endpoints = new DiscoveredDeviceEndpointRegistry();
        tasks = new FakeDeviceSyncTaskService();
        ISyncControlledHostedService[] hostedServices =
        [
            new FakeControlledHostedService("late", 30, calls),
            new FakeControlledHostedService("early", 10, calls)
        ];

        return new SyncRuntimeService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            identity,
            new EnrollmentRuntimeState(),
            syncIdentities,
            endpoints,
            tasks,
            hostedServices);
    }
}
