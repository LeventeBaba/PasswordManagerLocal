using PasswordManagerLocal.Common.Backend.Notifications;
using PasswordManagerLocal.Common.Backend.Abstractions.Notifications;
using PasswordManagerLocal.Common.Backend.Configuration;
using PasswordManagerLocal.Common.Backend.Hosting;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Models.Runtime;
using PasswordManagerLocal.Common.Tests.Fakes.Discovery;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Runtime;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using PasswordManagerLocal.Common.Core.Exceptions;
using static PasswordManagerLocal.Common.Tests.Backend.Hosting.BackendRuntimeTestSupport;

namespace PasswordManagerLocal.Common.Tests.Backend.Hosting;

[TestClass]
public sealed class BackendRuntimeStartupTests
{
    [TestMethod]
    public void InitialSnapshot_IsNotStarted()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var runtime = CreateRuntime(directory.Path, _ => Task.CompletedTask, new FakeSyncRuntimeService(), out _);

        Assert.AreEqual(BackendRuntimeState.NotStarted, runtime.Snapshot.State);
        Assert.AreEqual(BackendRuntimeFailureKind.None, runtime.Snapshot.FailureKind);
        Assert.AreEqual(
            InteractiveSessionLifecycleState.None,
            runtime.InteractiveSessionSnapshot.State);
    }


    [TestMethod]
    public async Task ConcurrentEnsureStarted_CreatesOneHost()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var releaseInitialization = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runtime = CreateRuntime(
            directory.Path,
            _ => releaseInitialization.Task,
            new FakeSyncRuntimeService(),
            out var hostCreations);

        var starts = Enumerable.Range(0, 10)
            .Select(_ => runtime.EnsureStartedAsync())
            .ToArray();

        await WaitForAsync(() => hostCreations() == 1);
        releaseInitialization.SetResult();
        await Task.WhenAll(starts);

        Assert.AreEqual(1, hostCreations());
        Assert.AreEqual(BackendRuntimeState.Ready, runtime.Snapshot.State);
        await runtime.DisposeAsync();
    }


    [TestMethod]
    public async Task RuntimeRestart_DisposesOldChangeSourceAndCreatesFreshIdentity()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var runtime = CreateRuntime(directory.Path, _ => Task.CompletedTask, new FakeSyncRuntimeService(), out _);

        await runtime.EnsureStartedAsync();
        var firstSource = runtime.ChangeSource;
        Assert.IsNotNull(firstSource);
        var activeFirstSource = firstSource!;
        var firstRuntimeId = activeFirstSource.CurrentPosition.RuntimeInstanceId;
        await using var subscription = activeFirstSource.Subscribe(capacity: 4);

        await runtime.StopAsync();

        Assert.IsNull(runtime.ChangeSource);
        var stoppedDeliveries = new List<BackendChangeDelivery>();
        await foreach (var delivery in subscription.ReadAllAsync())
            stoppedDeliveries.Add(delivery);
        Assert.AreEqual(0, stoppedDeliveries.Count);

        await runtime.EnsureStartedAsync();
        var secondSource = runtime.ChangeSource;
        Assert.IsNotNull(secondSource);
        Assert.AreNotEqual(firstRuntimeId, secondSource!.CurrentPosition.RuntimeInstanceId);
        await runtime.DisposeAsync();
    }


    [TestMethod]
    public async Task CallerCancellation_DoesNotCancelSharedStartup()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var releaseInitialization = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runtime = CreateRuntime(
            directory.Path,
            _ => releaseInitialization.Task,
            new FakeSyncRuntimeService(),
            out _);
        using var cancellation = new CancellationTokenSource();

        var cancelledWaiter = runtime.EnsureStartedAsync(cancellation.Token);
        var survivingWaiter = runtime.EnsureStartedAsync();
        cancellation.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await cancelledWaiter);
        releaseInitialization.SetResult();
        await survivingWaiter;

        Assert.AreEqual(BackendRuntimeState.Ready, runtime.Snapshot.State);
        await runtime.DisposeAsync();
    }


    [TestMethod]
    public async Task FailedStartup_CanBeRetriedWithANewHost()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var attempts = 0;
        var runtime = CreateRuntime(
            directory.Path,
            _ => ++attempts == 1
                ? Task.FromException(new InvalidOperationException("first failure"))
                : Task.CompletedTask,
            new FakeSyncRuntimeService(),
            out var hostCreations);

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await runtime.EnsureStartedAsync());
        Assert.AreEqual(BackendRuntimeState.Failed, runtime.Snapshot.State);

        await runtime.EnsureStartedAsync();

        Assert.AreEqual(2, hostCreations());
        Assert.AreEqual(BackendRuntimeState.Ready, runtime.Snapshot.State);
        await runtime.DisposeAsync();
    }


    [TestMethod]
    public async Task DeviceLockedFailure_TransitionsToWaitingAndCanRetry()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var keyAvailable = false;
        var hostCreations = 0;
        var paths = new BackendStoragePaths(directory.Path);
        var options = new BackendRuntimeOptions(
            paths,
            () => keyAvailable
                ? new TestKeyProtector()
                : throw new KeyProtectorUnavailableException(KeyProtectorUnavailableReason.DeviceLocked),
            static () => new FakeLocalDiscoveryNetworkLease(),
            (_, _) =>
            {
                hostCreations++;
                return CreateHost(new DelegateInitializationService(_ => Task.CompletedTask), new FakeSyncRuntimeService());
            });
        var runtime = new BackendRuntime(options);

        await Assert.ThrowsAsync<KeyProtectorUnavailableException>(async () => await runtime.EnsureStartedAsync());
        Assert.AreEqual(BackendRuntimeState.WaitingForDeviceUnlock, runtime.Snapshot.State);
        await Assert.ThrowsAsync<InvalidOperationException>(() => runtime.ResetDatabaseAndRestartAsync());

        keyAvailable = true;
        await runtime.EnsureStartedAsync();

        Assert.AreEqual(1, hostCreations);
        Assert.AreEqual(BackendRuntimeState.Ready, runtime.Snapshot.State);
        await runtime.DisposeAsync();
    }


    [TestMethod]
    public async Task DelayedSynchronizationNotification_CannotRestoreAnObsoleteRunningState()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var sync = new FakeSyncRuntimeService();
        var runtime = CreateRuntime(directory.Path, _ => Task.CompletedTask, sync, out _);
        await runtime.EnsureStartedAsync();
        await sync.StartAsync();
        var obsolete = sync.Snapshot;
        await sync.StopAsync();
        sync.ReplayStateNotification(obsolete);
        Assert.AreEqual(SyncRuntimeState.Disabled, runtime.SyncSnapshot.State);
        await runtime.DisposeAsync();
    }


    [TestMethod]
    public async Task SyncFailure_LeavesBackendReadyAndMarksSyncDegraded()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var syncFailure = new InvalidOperationException("sync failed");
        var syncRuntime = new FakeSyncRuntimeService { RefreshFailure = syncFailure };
        var runtime = CreateRuntime(directory.Path, _ => Task.CompletedTask, syncRuntime, out _);

        await runtime.EnsureStartedAsync();
        await WaitForAsync(() => runtime.SyncSnapshot.State == SyncRuntimeState.Degraded);

        Assert.AreEqual(BackendRuntimeState.Ready, runtime.Snapshot.State);
        Assert.AreSame(syncFailure, runtime.SyncSnapshot.Failure);
        await using var session = await runtime.OpenInteractiveSessionAsync();
        Assert.IsNotNull(session.Endpoints);
        await runtime.DisposeAsync();
    }


    [TestMethod]
    public async Task CleanupFailureIsFailClosedUntilCoordinatorRecoveryCompletes()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var cleanupFailure = new InvalidOperationException("interactive reset failed");
        var hostCreations = 0;
        var options = new BackendRuntimeOptions(
            new BackendStoragePaths(directory.Path),
            static () => new TestKeyProtector(),
            static () => new FakeLocalDiscoveryNetworkLease(),
            (_, _) =>
            {
                hostCreations++;
                return CreateHost(
                    new DelegateInitializationService(_ => Task.CompletedTask),
                    new FakeSyncRuntimeService(),
                    interactiveResetter: new FakeInteractiveSensitiveStateResetter
                    {
                        ResetFailure = hostCreations == 1 ? cleanupFailure : null
                    },
                    interactiveSessionState: new FakeInteractiveSessionStateService(isActive: false));
            });
        var runtime = new BackendRuntime(options);
        var coordinator = new BackendRuntimeLifetimeCoordinator(runtime);
        await using var backgroundLease = await coordinator.AcquireAsync(
            BackendLifetimeReason.BackgroundSync);
        await using var interactiveLease = await coordinator.AcquireAsync(
            BackendLifetimeReason.InteractiveUi);
        var session = await runtime.OpenInteractiveSessionAsync();

        await Assert.ThrowsAsync<AggregateException>(async () => await session.DisposeAsync());

        Assert.AreEqual(
            InteractiveSessionLifecycleState.CleanupFailed,
            runtime.InteractiveSessionSnapshot.State);
        Assert.IsTrue(runtime.InteractiveSessionSnapshot.RequiresRecovery);
        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await runtime.OpenInteractiveSessionAsync());

        await coordinator.RecoverRuntimeAsync();

        Assert.AreEqual(2, hostCreations);
        Assert.AreEqual(BackendRuntimeState.Ready, runtime.Snapshot.State);
        Assert.AreEqual(
            InteractiveSessionLifecycleState.None,
            runtime.InteractiveSessionSnapshot.State);
        Assert.AreEqual(
            BackendLifetimeReason.InteractiveUi | BackendLifetimeReason.BackgroundSync,
            coordinator.ActiveReasons);

        await using var recoveredSession = await runtime.OpenInteractiveSessionAsync();
        Assert.IsNotNull(recoveredSession.Endpoints);
    }


    [TestMethod]
    public async Task SuccessfulStartup_RaisesStartingThenReady()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var runtime = CreateRuntime(
            directory.Path,
            _ => Task.CompletedTask,
            new FakeSyncRuntimeService(),
            out _);
        var states = new List<BackendRuntimeState>();
        runtime.StateChanged += (_, args) => states.Add(args.Current.State);

        await runtime.EnsureStartedAsync();

        CollectionAssert.AreEqual(
            new[] { BackendRuntimeState.Starting, BackendRuntimeState.Ready },
            states);
        await runtime.DisposeAsync();
    }


    [TestMethod]
    public async Task ThrowingStateObserver_DoesNotBreakStartup()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var runtime = CreateRuntime(
            directory.Path,
            _ => Task.CompletedTask,
            new FakeSyncRuntimeService(),
            out _);
        runtime.StateChanged += (_, _) => throw new InvalidOperationException("observer failure");

        await runtime.EnsureStartedAsync();

        Assert.AreEqual(BackendRuntimeState.Ready, runtime.Snapshot.State);
        await runtime.DisposeAsync();
    }


    [TestMethod]
    public async Task StopFailureLeavesRuntimeInTruthfulFailedState()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var calls = new List<string>();
        var hostedService = new FakeBackendHostedService(
            "failing-stop",
            calls,
            throwOnStop: true);
        var hostCreations = 0;
        var options = new BackendRuntimeOptions(
            new BackendStoragePaths(directory.Path),
            static () => new TestKeyProtector(),
            static () => new FakeLocalDiscoveryNetworkLease(),
            (_, _) =>
            {
                hostCreations++;
                return CreateHost(
                    new DelegateInitializationService(_ => Task.CompletedTask),
                    new FakeSyncRuntimeService(),
                    backendHostedService: hostedService);
            });
        var runtime = new BackendRuntime(options);

        await runtime.EnsureStartedAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await runtime.StopAsync());

        Assert.AreEqual(BackendRuntimeState.Failed, runtime.Snapshot.State);
        Assert.AreEqual(BackendRuntimeFailureKind.ShutdownFailure, runtime.Snapshot.FailureKind);
        CollectionAssert.Contains(calls, "stop:failing-stop");

        var restartFailure = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await runtime.EnsureStartedAsync());
        StringAssert.Contains(restartFailure.Message, "Runtime recreation is required");
        Assert.AreEqual(1, hostCreations);
        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await runtime.DisposeAsync());
    }


    [TestMethod]
    public async Task StopThenStart_CreatesANewHost()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var runtime = CreateRuntime(
            directory.Path,
            _ => Task.CompletedTask,
            new FakeSyncRuntimeService(),
            out var hostCreations);

        await runtime.EnsureStartedAsync();
        await runtime.StopAsync();
        await runtime.EnsureStartedAsync();

        Assert.AreEqual(2, hostCreations());
        Assert.AreEqual(BackendRuntimeState.Ready, runtime.Snapshot.State);
        await runtime.DisposeAsync();
    }


    [TestMethod]
    public void RuntimeCreation_RejectsNullRequiredDependencies()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var paths = new BackendStoragePaths(directory.Path);

        Assert.Throws<ArgumentNullException>(() => BackendRuntimeFactory.Create(
            null!,
            static () => new TestKeyProtector(),
            static () => new FakeLocalDiscoveryNetworkLease()));
        Assert.Throws<ArgumentNullException>(() => BackendRuntimeFactory.Create(
            paths,
            null!,
            static () => new FakeLocalDiscoveryNetworkLease()));
        Assert.Throws<ArgumentNullException>(() => BackendRuntimeFactory.Create(
            paths,
            static () => new TestKeyProtector(),
            null!));
    }


    [TestMethod]
    public async Task FactoryReturningNull_FailsStartup()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var composition = BackendRuntimeFactory.Create(
            new BackendStoragePaths(directory.Path),
            static () => null!,
            static () => new FakeLocalDiscoveryNetworkLease());
        await using var runtime = composition.Runtime;

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await composition.LifetimeCoordinator.AcquireAsync(BackendLifetimeReason.InteractiveUi));

        StringAssert.Contains(failure.Message, "platform key-protector factory returned null");
        Assert.AreEqual(BackendRuntimeState.Failed, runtime.Snapshot.State);
        Assert.AreEqual(BackendLifetimeReason.None, composition.LifetimeCoordinator.ActiveReasons);
    }
}
