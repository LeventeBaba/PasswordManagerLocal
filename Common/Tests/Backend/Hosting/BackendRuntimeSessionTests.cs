using PasswordManagerLocal.Common.Backend.Configuration;
using PasswordManagerLocal.Common.Backend.Hosting;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Models.Runtime;
using PasswordManagerLocal.Common.Tests.Fakes.Discovery;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Runtime;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using static PasswordManagerLocal.Common.Tests.Backend.Hosting.BackendRuntimeTestSupport;

namespace PasswordManagerLocal.Common.Tests.Backend.Hosting;

[TestClass]
public sealed class BackendRuntimeSessionTests
{
    [TestMethod]
    public async Task InteractiveSession_OpensOnlyAfterReadinessAndIsExclusive()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var releaseInitialization = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runtime = CreateRuntime(
            directory.Path,
            _ => releaseInitialization.Task,
            new FakeSyncRuntimeService(),
            out _);

        var sessionTask = runtime.OpenInteractiveSessionAsync();
        Assert.IsFalse(sessionTask.IsCompleted);
        releaseInitialization.SetResult();

        await using var session = await sessionTask;
        Assert.IsNotNull(session.Endpoints);
        Assert.AreEqual(
            InteractiveSessionLifecycleState.Active,
            runtime.InteractiveSessionSnapshot.State);
        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await runtime.OpenInteractiveSessionAsync());

        await session.DisposeAsync();
        await using var reopenedSession = await runtime.OpenInteractiveSessionAsync();
        Assert.IsNotNull(reopenedSession.Endpoints);
        await runtime.DisposeAsync();
    }


    [TestMethod]
    public async Task OpeningStateRejectsConcurrentInteractiveAttachment()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var releaseStart = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var interactiveHostedService = new FakeInteractiveBackendHostedService
        {
            StartBlock = releaseStart.Task
        };
        var options = new BackendRuntimeOptions(
            new BackendStoragePaths(directory.Path),
            static () => new TestKeyProtector(),
            static () => new FakeLocalDiscoveryNetworkLease(),
            (_, _) => CreateHost(
                new DelegateInitializationService(_ => Task.CompletedTask),
                new FakeSyncRuntimeService(),
                interactiveHostedService: interactiveHostedService));
        var runtime = new BackendRuntime(options);
        await runtime.EnsureStartedAsync();

        var opening = runtime.OpenInteractiveSessionAsync();
        await WaitForAsync(() =>
            runtime.InteractiveSessionSnapshot.State == InteractiveSessionLifecycleState.Opening);

        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await runtime.OpenInteractiveSessionAsync());

        releaseStart.TrySetResult();
        var session = await opening;
        Assert.AreEqual(
            InteractiveSessionLifecycleState.Active,
            runtime.InteractiveSessionSnapshot.State);

        await session.DisposeAsync();
        await runtime.DisposeAsync();
    }


    [TestMethod]
    public async Task CancellationDuringOpeningCleansPartialStateAndAllowsRetry()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var neverComplete = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var hostedService = new FakeInteractiveBackendHostedService
        {
            StartBlock = neverComplete.Task
        };
        var resetter = new FakeInteractiveSensitiveStateResetter();
        var sessionState = new FakeInteractiveSessionStateService(isActive: false);
        var options = new BackendRuntimeOptions(
            new BackendStoragePaths(directory.Path),
            static () => new TestKeyProtector(),
            static () => new FakeLocalDiscoveryNetworkLease(),
            (_, _) => CreateHost(
                new DelegateInitializationService(_ => Task.CompletedTask),
                new FakeSyncRuntimeService(),
                interactiveResetter: resetter,
                interactiveSessionState: sessionState,
                interactiveHostedService: hostedService));
        var runtime = new BackendRuntime(options);
        await runtime.EnsureStartedAsync();
        using var cancellation = new CancellationTokenSource();

        var opening = runtime.OpenInteractiveSessionAsync(cancellation.Token);
        await WaitForAsync(() =>
            runtime.InteractiveSessionSnapshot.State == InteractiveSessionLifecycleState.Opening);
        cancellation.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await opening);
        Assert.AreEqual(
            InteractiveSessionLifecycleState.None,
            runtime.InteractiveSessionSnapshot.State);
        Assert.IsFalse(sessionState.IsActive);
        Assert.IsTrue(hostedService.StopCalls >= 1);
        Assert.IsTrue(resetter.ResetCalls >= 1);

        hostedService.StartBlock = Task.CompletedTask;
        var session = await runtime.OpenInteractiveSessionAsync();
        Assert.AreEqual(
            InteractiveSessionLifecycleState.Active,
            runtime.InteractiveSessionSnapshot.State);
        await session.DisposeAsync();
        await runtime.DisposeAsync();
    }


    [TestMethod]
    public async Task RuntimeStopDuringOpeningCannotPublishAnActiveSession()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var releaseStart = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var hostedService = new FakeInteractiveBackendHostedService
        {
            StartBlock = releaseStart.Task
        };
        var resetter = new FakeInteractiveSensitiveStateResetter();
        var sessionState = new FakeInteractiveSessionStateService(isActive: false);
        var options = new BackendRuntimeOptions(
            new BackendStoragePaths(directory.Path),
            static () => new TestKeyProtector(),
            static () => new FakeLocalDiscoveryNetworkLease(),
            (_, _) => CreateHost(
                new DelegateInitializationService(_ => Task.CompletedTask),
                new FakeSyncRuntimeService(),
                interactiveResetter: resetter,
                interactiveSessionState: sessionState,
                interactiveHostedService: hostedService));
        var runtime = new BackendRuntime(options);
        await runtime.EnsureStartedAsync();

        var opening = runtime.OpenInteractiveSessionAsync();
        await WaitForAsync(() =>
            runtime.InteractiveSessionSnapshot.State == InteractiveSessionLifecycleState.Opening);
        var stopping = runtime.StopAsync();
        await WaitForAsync(() => runtime.Snapshot.State == BackendRuntimeState.Stopping);
        releaseStart.TrySetResult();

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await opening);
        await stopping;
        Assert.AreEqual(BackendRuntimeState.Stopped, runtime.Snapshot.State);
        Assert.AreEqual(
            InteractiveSessionLifecycleState.None,
            runtime.InteractiveSessionSnapshot.State);
        Assert.IsFalse(runtime.InteractiveSessionSnapshot.AcceptsOperations);
        Assert.IsFalse(sessionState.IsActive);

        await runtime.DisposeAsync();
    }


    [TestMethod]
    public async Task BackgroundStartupDoesNotResolveEndpointsOrActivateInteractiveState()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var endpointResolutions = 0;
        var sessionState = new FakeInteractiveSessionStateService(isActive: false);
        var resetter = new FakeInteractiveSensitiveStateResetter();
        var syncRuntime = new FakeSyncRuntimeService();
        var options = new BackendRuntimeOptions(
            new BackendStoragePaths(directory.Path),
            static () => new TestKeyProtector(),
            static () => new FakeLocalDiscoveryNetworkLease(),
            (_, _) => CreateHost(
                new DelegateInitializationService(_ => Task.CompletedTask),
                syncRuntime,
                () => endpointResolutions++,
                resetter,
                sessionState));
        var runtime = new BackendRuntime(options);

        await runtime.EnsureStartedAsync();

        Assert.AreEqual(0, endpointResolutions);
        Assert.IsFalse(sessionState.IsActive);

        var session = await runtime.OpenInteractiveSessionAsync();
        var endpoints = session.Endpoints;
        Assert.AreEqual(1, endpointResolutions);
        Assert.IsTrue(sessionState.IsActive);

        await session.DisposeAsync();
        Assert.IsFalse(sessionState.IsActive);
        Assert.AreEqual(1, resetter.ResetCalls);
        Assert.AreEqual(BackendRuntimeState.Ready, runtime.Snapshot.State);
        Assert.AreEqual(0, syncRuntime.StopCalls);
        await Assert.ThrowsAsync<ObjectDisposedException>(
            async () => await endpoints.GetLocalDeviceInfoAsync());

        await runtime.DisposeAsync();
    }


    [TestMethod]
    public async Task InteractiveEndpointFacadeIsResolvedForEachSession()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var endpointResolutions = 0;
        var options = new BackendRuntimeOptions(
            new BackendStoragePaths(directory.Path),
            static () => new TestKeyProtector(),
            static () => new FakeLocalDiscoveryNetworkLease(),
            (_, _) => CreateHost(
                new DelegateInitializationService(_ => Task.CompletedTask),
                new FakeSyncRuntimeService(),
                () => endpointResolutions++));
        var runtime = new BackendRuntime(options);

        await runtime.EnsureStartedAsync();
        await using (var firstSession = await runtime.OpenInteractiveSessionAsync())
            Assert.IsNotNull(firstSession.Endpoints);

        await using (var secondSession = await runtime.OpenInteractiveSessionAsync())
            Assert.IsNotNull(secondSession.Endpoints);

        Assert.AreEqual(2, endpointResolutions);
        await runtime.DisposeAsync();
    }


    [TestMethod]
    public async Task InteractiveClosingRejectsNewCallsAndWaitsForAdmittedOperation()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var runtime = CreateRuntime(
            directory.Path,
            _ => Task.CompletedTask,
            new FakeSyncRuntimeService(),
            out _);
        await runtime.EnsureStartedAsync();
        var session = (InteractiveBackendSession)await runtime.OpenInteractiveSessionAsync();
        var endpoints = session.Endpoints;
        var operationStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseOperation = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var operation = session.ExecuteAsync(async _ =>
        {
            operationStarted.TrySetResult();
            await releaseOperation.Task;
        });

        await operationStarted.Task;
        var disposal = session.DisposeAsync().AsTask();
        await WaitForAsync(() =>
            runtime.InteractiveSessionSnapshot.State == InteractiveSessionLifecycleState.Closing);

        Assert.IsFalse(disposal.IsCompleted);
        await Assert.ThrowsAsync<ObjectDisposedException>(
            async () => await endpoints.GetLocalDeviceInfoAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await runtime.OpenInteractiveSessionAsync());

        releaseOperation.TrySetResult();
        await operation;
        await disposal;
        Assert.AreEqual(
            InteractiveSessionLifecycleState.None,
            runtime.InteractiveSessionSnapshot.State);
        Assert.AreEqual(BackendRuntimeState.Ready, runtime.Snapshot.State);
        await runtime.DisposeAsync();
    }


    [TestMethod]
    public async Task MultipleInteractiveCleanupFailuresAggregateAndDuplicateDisposalIsSafe()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var hostedStopFailure = new InvalidOperationException("interactive hosted stop failed");
        var resetFailure = new InvalidOperationException("interactive reset failed");
        var interactiveHostedService = new FakeInteractiveBackendHostedService
        {
            StopFailure = hostedStopFailure
        };
        var resetter = new FakeInteractiveSensitiveStateResetter
        {
            ResetFailure = resetFailure
        };
        var options = new BackendRuntimeOptions(
            new BackendStoragePaths(directory.Path),
            static () => new TestKeyProtector(),
            static () => new FakeLocalDiscoveryNetworkLease(),
            (_, _) => CreateHost(
                new DelegateInitializationService(_ => Task.CompletedTask),
                new FakeSyncRuntimeService(),
                interactiveResetter: resetter,
                interactiveSessionState: new FakeInteractiveSessionStateService(isActive: false),
                interactiveHostedService: interactiveHostedService));
        var runtime = new BackendRuntime(options);
        await runtime.EnsureStartedAsync();
        var session = await runtime.OpenInteractiveSessionAsync();

        await Assert.ThrowsAsync<AggregateException>(
            async () => await session.DisposeAsync());

        Assert.AreEqual(
            InteractiveSessionLifecycleState.CleanupFailed,
            runtime.InteractiveSessionSnapshot.State);
        var recordedFailure = runtime.InteractiveSessionSnapshot.Failure as AggregateException;
        Assert.IsNotNull(recordedFailure);
        var flattenedFailures = recordedFailure.Flatten().InnerExceptions;
        CollectionAssert.Contains(flattenedFailures.ToList(), hostedStopFailure);
        CollectionAssert.Contains(flattenedFailures.ToList(), resetFailure);
        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await runtime.OpenInteractiveSessionAsync());

        var stopCalls = interactiveHostedService.StopCalls;
        var resetCalls = resetter.ResetCalls;
        await Assert.ThrowsAsync<AggregateException>(
            async () => await session.DisposeAsync());
        Assert.AreEqual(stopCalls, interactiveHostedService.StopCalls);
        Assert.AreEqual(resetCalls, resetter.ResetCalls);

        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await runtime.DisposeAsync());
    }


    [TestMethod]
    public async Task FailedOpeningWithCleanupFailureDoesNotLeaveActiveSession()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var startFailure = new InvalidOperationException("interactive start failed");
        var resetFailure = new InvalidOperationException("interactive reset failed");
        var interactiveHostedService = new FakeInteractiveBackendHostedService
        {
            StartFailure = startFailure
        };
        var resetter = new FakeInteractiveSensitiveStateResetter
        {
            ResetFailure = resetFailure
        };
        var options = new BackendRuntimeOptions(
            new BackendStoragePaths(directory.Path),
            static () => new TestKeyProtector(),
            static () => new FakeLocalDiscoveryNetworkLease(),
            (_, _) => CreateHost(
                new DelegateInitializationService(_ => Task.CompletedTask),
                new FakeSyncRuntimeService(),
                interactiveResetter: resetter,
                interactiveSessionState: new FakeInteractiveSessionStateService(isActive: false),
                interactiveHostedService: interactiveHostedService));
        var runtime = new BackendRuntime(options);
        await runtime.EnsureStartedAsync();

        await Assert.ThrowsAsync<AggregateException>(
            async () => await runtime.OpenInteractiveSessionAsync());

        Assert.AreEqual(
            InteractiveSessionLifecycleState.CleanupFailed,
            runtime.InteractiveSessionSnapshot.State);
        Assert.IsFalse(runtime.InteractiveSessionSnapshot.AcceptsOperations);
        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await runtime.OpenInteractiveSessionAsync());
        await runtime.DisposeAsync();
    }


    [TestMethod]
    public async Task RuntimeShutdownRejectsNewWorkAndDrainsAdmittedInteractiveOperation()
    {
        using var directory = new BackendRuntimeTestDirectory();
        var runtime = CreateRuntime(
            directory.Path,
            _ => Task.CompletedTask,
            new FakeSyncRuntimeService(),
            out _);
        await runtime.EnsureStartedAsync();
        var session = (InteractiveBackendSession)await runtime.OpenInteractiveSessionAsync();
        var endpoints = session.Endpoints;
        var operationStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseOperation = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var operation = session.ExecuteAsync(async _ =>
        {
            operationStarted.TrySetResult();
            await releaseOperation.Task;
        });

        await operationStarted.Task;
        var stopping = runtime.StopAsync();
        await WaitForAsync(() =>
            runtime.InteractiveSessionSnapshot.State == InteractiveSessionLifecycleState.Closing);

        Assert.IsFalse(stopping.IsCompleted);
        await Assert.ThrowsAsync<ObjectDisposedException>(
            async () => await endpoints.GetLocalDeviceInfoAsync());

        releaseOperation.TrySetResult();
        await operation;
        await stopping;
        Assert.AreEqual(BackendRuntimeState.Stopped, runtime.Snapshot.State);
        Assert.AreEqual(
            InteractiveSessionLifecycleState.None,
            runtime.InteractiveSessionSnapshot.State);

        await session.DisposeAsync();
        await runtime.DisposeAsync();
    }
}
