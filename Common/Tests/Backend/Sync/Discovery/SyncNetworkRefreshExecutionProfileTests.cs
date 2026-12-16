using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Tests.Fakes.Discovery;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Runtime;
using System.Net;
using PasswordManagerLocal.Common.Backend.Constants;
using PasswordManagerLocal.Common.Backend.Models.Runtime;

namespace PasswordManagerLocal.Common.Tests.Backend.Sync.Discovery;

[TestClass]
public sealed class SyncNetworkRefreshExecutionProfileTests
{
    [TestMethod]
    public async Task PassiveIngress_KeepsNetworkEventsAfterActiveStop_WithoutIdlePolling()
    {
        var profiles = CreateProfiles(TimeSpan.FromMilliseconds(20), isInteractive: false);
        var addresses = new FakeLocalNetworkAddressService();
        await using var fixture = new SyncNetworkRefreshFixture(profiles, addresses);
        var service = fixture.Service;
        await service.StartPassiveAsync(CancellationToken.None);
        await service.StopAsync(CancellationToken.None);
        addresses.MulticastInterfaceAddresses = [IPAddress.Parse("192.168.1.42")];
        profiles.SetProfile(CreateProfile(TimeSpan.FromMilliseconds(20)), isInteractive: true);
        await Task.Delay(TimeSpan.FromMilliseconds(100));
        Assert.IsFalse(service.HasPendingRefresh, "Keeping passive ingress after stopping must not leave the fallback poller running.");
        service.NotifyNetworkChange();
        Assert.IsTrue(service.HasPendingRefresh);
        await service.StopPassiveAsync(CancellationToken.None);
        service.NotifyNetworkChange();
        Assert.IsFalse(service.HasPendingRefresh);
    }


    [TestMethod]
    public async Task BackgroundPollingWait_InteractiveProfileChangeWakesImmediately()
    {
        var profiles = CreateProfiles(TimeSpan.FromSeconds(30), isInteractive: false);
        var networkAddresses = new FakeLocalNetworkAddressService();
        await using var fixture = new SyncNetworkRefreshFixture(profiles, networkAddresses);
        var service = fixture.Service;
        await service.StartAsync(CancellationToken.None);
        networkAddresses.MulticastInterfaceAddresses = [IPAddress.Parse("192.168.1.11")];

        profiles.SetProfile(CreateProfile(TimeSpan.FromMilliseconds(20)), isInteractive: true);

        await WaitForAsync(() => service.HasPendingRefresh);
        await service.StopAsync(CancellationToken.None);
    }


    [TestMethod]
    public async Task OperatingSystemNetworkEvent_SchedulesRefreshWithoutWaitingForPollingInterval()
    {
        var profiles = CreateProfiles(TimeSpan.FromSeconds(30), isInteractive: false);
        await using var fixture = new SyncNetworkRefreshFixture(profiles, new FakeLocalNetworkAddressService());
        var service = fixture.Service;
        await service.StartAsync(CancellationToken.None);

        service.NotifyNetworkChange();

        Assert.IsTrue(service.HasPendingRefresh);
        await service.StopAsync(CancellationToken.None);
    }


    [TestMethod]
    public async Task DuplicateNetworkEvent_WithUnchangedSignature_DoesNotRestartNetworking()
    {
        var profiles = CreateProfiles(TimeSpan.FromSeconds(30), isInteractive: false);
        var networkAddresses = new FakeLocalNetworkAddressService();
        var syncTasks = new FakeDeviceSyncTaskService();
        await using var fixture = new SyncNetworkRefreshFixture(profiles, networkAddresses, syncTasks);
        var service = fixture.Service;
        await service.StartAsync(CancellationToken.None);

        try
        {
            service.NotifyNetworkChange();
            Assert.IsTrue(service.HasPendingRefresh);
            await WaitForAsync(() => !service.HasPendingRefresh, TimeSpan.FromSeconds(6));
            // The pending flag is cleared just before the asynchronous refresh
            // decision; allow that decision to finish before asserting.
            await Task.Delay(100);

            Assert.AreEqual(0, syncTasks.StopAllCalls,
                "An OS notification with no effective network change must not stop sync workers.");
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }
    }


    [TestMethod]
    [DoNotParallelize]
    public async Task ConcurrentProfileAndNetworkChanges_StopWorkersAndRestartDiscovery()
    {
        var profiles = CreateProfiles(TimeSpan.FromSeconds(30), isInteractive: false);
        var networkAddresses = new FakeLocalNetworkAddressService();
        var refreshStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var syncTasks = new FakeDeviceSyncTaskService();
        var transport = new FakeLocalDiscoveryTransport();
        await using var fixture = new SyncNetworkRefreshFixture(profiles, networkAddresses, syncTasks, transport);
        var service = fixture.Service;
        await fixture.StartDiscoveryAsync();
        transport.OnStart = () => refreshStarted.TrySetResult();
        await service.StartAsync(CancellationToken.None);
        networkAddresses.MulticastInterfaceAddresses = [IPAddress.Parse("192.168.1.12")];

        // Both notifications arrive within the debounce window. The long poll interval
        // avoids repeated observations of the old signature while the refresh is pending.
        await Task.WhenAll(
            Task.Run(() => profiles.SetProfile(CreateProfile(TimeSpan.FromSeconds(30)), isInteractive: true)),
            Task.Run(service.NotifyNetworkChange));

        var debounce = TimeSpan.FromSeconds(SyncConstants.NetworkRefreshDebounceSeconds);
        await refreshStarted.Task.WaitAsync(debounce + TimeSpan.FromSeconds(5));
        await service.StopPassiveAsync(CancellationToken.None);

        Assert.AreEqual(1, syncTasks.StopAllCalls);
        Assert.AreEqual(1, transport.StopCalls);
        Assert.AreEqual(2, transport.StartCalls);
        Assert.IsFalse(service.RequiresProcessRestart);
    }


    [TestMethod]
    public async Task Stop_CancelsPollingWaitAndProfileChangeDoesNotRestartIt()
    {
        var profiles = CreateProfiles(TimeSpan.FromSeconds(30), isInteractive: false);
        await using var fixture = new SyncNetworkRefreshFixture(profiles, new FakeLocalNetworkAddressService());
        var service = fixture.Service;
        await service.StartAsync(CancellationToken.None);

        await service.StopAsync(CancellationToken.None);
        profiles.SetProfile(CreateProfile(TimeSpan.FromMilliseconds(20)), isInteractive: true);
        service.NotifyNetworkChange();

        Assert.IsFalse(service.HasPendingRefresh);
    }


    private static FakeBackendExecutionProfileProvider CreateProfiles(TimeSpan interval, bool isInteractive)
    {
        var provider = new FakeBackendExecutionProfileProvider();
        provider.SetProfile(CreateProfile(interval), isInteractive);
        return provider;
    }


    private static BackendExecutionProfile CreateProfile(TimeSpan interval) =>
        new(interval, interval, TimeSpan.FromSeconds(35));


    private static async Task WaitForAsync(Func<bool> condition, TimeSpan? timeout = null)
    {
        var deadline = DateTimeOffset.UtcNow.Add(timeout ?? TimeSpan.FromSeconds(2));
        while (!condition())
        {
            if (DateTimeOffset.UtcNow >= deadline)
                Assert.Fail("The expected network refresh trigger did not occur.");

            await Task.Delay(10);
        }
    }
}
