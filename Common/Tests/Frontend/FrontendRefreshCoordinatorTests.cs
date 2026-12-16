using System.Collections.Concurrent;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Models.Notifications;
using PasswordManagerLocal.Common.Core.Models.Runtime;
using PasswordManagerLocal.Common.Frontend.Abstractions.Refresh;
using PasswordManagerLocal.Common.Frontend.Services.Refresh;

namespace PasswordManagerLocal.Common.Tests.Frontend;

[TestClass]
public sealed class FrontendRefreshCoordinatorTests
{
    private static readonly Guid RuntimeId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    [TestMethod]
    public async Task StartWithoutReconciliationMarkerDoesNotScheduleStatusReads()
    {
        var source = new FakeChangeHintSource(RuntimeId);
        var delay = new FakeRefreshDelay();
        var endpoints = new FakeFrontendRefreshEndpointClient();
        var target = new FakeFrontendRefreshTarget(endpoints)
        {
            VisiblePages = [FrontendRefreshPage.AuthenticationSessions, FrontendRefreshPage.Enrollment]
        };
        await using var coordinator = CreateCoordinator(source, target, delay);
        coordinator.Start(target.VisiblePages, new FrontendChangeStreamStart(RuntimeId, 0, false));

        await coordinator.WaitForIdleAsync();

        Assert.AreEqual(0, target.RevalidationCount);
        Assert.AreEqual(0, endpoints.Calls.Count);
        Assert.AreEqual(0, delay.ScheduledCount);
    }


    [TestMethod]
    public async Task BurstMergesScopesAndUsesOneCachedDeviceRead()
    {
        var source = new FakeChangeHintSource(RuntimeId);
        var delay = new FakeRefreshDelay();
        var endpoints = new FakeFrontendRefreshEndpointClient();
        var target = new FakeFrontendRefreshTarget(endpoints)
        {
            VisiblePages = [FrontendRefreshPage.Passwords, FrontendRefreshPage.Devices]
        };
        await using var coordinator = CreateCoordinator(source, target, delay);
        coordinator.Start(target.VisiblePages, new FrontendChangeStreamStart(RuntimeId, 0, false));

        source.Publish(1, FrontendChangeScope.Passwords);
        source.Publish(2, FrontendChangeScope.Devices);
        source.Publish(3, FrontendChangeScope.DevicePresence);
        await delay.WaitForScheduledCountAsync(3);
        delay.AdvanceAll();

        await endpoints.WaitForCallCountAsync(2);
        await coordinator.WaitForIdleAsync();
        Assert.AreEqual(1, endpoints.Calls.Count(call => call.Page == FrontendRefreshPage.Passwords));
        Assert.IsTrue(target.Dispatcher.DispatchCount > 0);
        var deviceCall = endpoints.Calls.Single(call => call.Page == FrontendRefreshPage.Devices);
        Assert.AreEqual(
            FrontendChangeScope.Devices | FrontendChangeScope.DevicePresence,
            deviceCall.Scopes);
        Assert.AreEqual(1, endpoints.MaximumConcurrentCalls);
    }


    [TestMethod]
    public async Task SequenceGapRequestsFullAuthoritativeReconciliation()
    {
        var source = new FakeChangeHintSource(RuntimeId);
        var delay = new FakeRefreshDelay();
        var endpoints = new FakeFrontendRefreshEndpointClient();
        var target = new FakeFrontendRefreshTarget(endpoints)
        {
            VisiblePages = Enum.GetValues<FrontendRefreshPage>()
        };
        await using var coordinator = CreateCoordinator(source, target, delay);
        coordinator.Start(target.VisiblePages, new FrontendChangeStreamStart(RuntimeId, 0, false));

        source.Publish(1, FrontendChangeScope.Passwords);
        await delay.WaitForScheduledCountAsync(1);
        delay.AdvanceAll();
        await endpoints.WaitForCallCountAsync(1);
        await coordinator.WaitForIdleAsync();

        source.Publish(3, FrontendChangeScope.Passwords);
        await delay.WaitForScheduledCountAsync(2);
        delay.AdvanceAll();
        await endpoints.WaitForCallCountAsync(8);
        await coordinator.WaitForIdleAsync();

        Assert.AreEqual(
            Enum.GetValues<FrontendRefreshPage>().Length,
            endpoints.Calls.Skip(1).Select(call => call.Page).Distinct().Count());
        Assert.IsTrue(endpoints.Calls.Any(call => call.Page == FrontendRefreshPage.AuthenticationSessions));
        Assert.AreEqual(1, target.RevalidationCount);
    }


    [TestMethod]
    public async Task StartMarkerReconnectMarkerAndResumeRequestFullReconciliation()
    {
        var source = new FakeChangeHintSource(RuntimeId);
        var delay = new FakeRefreshDelay();
        var endpoints = new FakeFrontendRefreshEndpointClient();
        var target = new FakeFrontendRefreshTarget(endpoints)
        {
            VisiblePages = Enum.GetValues<FrontendRefreshPage>()
        };
        await using var coordinator = CreateCoordinator(source, target, delay);
        coordinator.Start(target.VisiblePages, new FrontendChangeStreamStart(RuntimeId, 0, true));

        await delay.WaitForScheduledCountAsync(1);
        delay.AdvanceAll();
        await endpoints.WaitForCallCountAsync(7);
        await coordinator.WaitForIdleAsync();

        source.PublishMarker(0, RuntimeId);
        await delay.WaitForScheduledCountAsync(2);
        delay.AdvanceAll();
        await endpoints.WaitForCallCountAsync(14);
        await coordinator.WaitForIdleAsync();

        coordinator.RequestAuthoritativeRefresh();
        await delay.WaitForScheduledCountAsync(3);
        delay.AdvanceAll();
        await endpoints.WaitForCallCountAsync(21);
        await coordinator.WaitForIdleAsync();

        Assert.AreEqual(21, endpoints.Calls.Count);
        Assert.AreEqual(3, target.RevalidationCount);
    }


    [TestMethod]
    public async Task HiddenPageBecomesDirtyAndRefreshesWhenShown()
    {
        var source = new FakeChangeHintSource(RuntimeId);
        var delay = new FakeRefreshDelay();
        var endpoints = new FakeFrontendRefreshEndpointClient();
        var target = new FakeFrontendRefreshTarget(endpoints)
        {
            VisiblePages = [FrontendRefreshPage.Passwords]
        };
        await using var coordinator = CreateCoordinator(source, target, delay);
        coordinator.Start(target.VisiblePages, new FrontendChangeStreamStart(RuntimeId, 0, false));

        source.Publish(1, FrontendChangeScope.Devices);
        await delay.WaitForScheduledCountAsync(1);
        delay.AdvanceAll();
        await coordinator.WaitForIdleAsync();

        Assert.IsTrue(coordinator.IsDirty(FrontendRefreshPage.Devices));
        Assert.AreEqual(0, endpoints.Calls.Count);

        target.VisiblePages = [FrontendRefreshPage.Devices];
        coordinator.OnNavigationChanged(target.VisiblePages);
        await delay.WaitForScheduledCountAsync(2);
        delay.AdvanceAll();
        await endpoints.WaitForCallCountAsync(1);
        await coordinator.WaitForIdleAsync();

        Assert.IsFalse(coordinator.IsDirty(FrontendRefreshPage.Devices));
        Assert.AreEqual(FrontendChangeScope.Devices,
            endpoints.Calls[0].Scopes & (FrontendChangeScope.Devices | FrontendChangeScope.DevicePresence));
    }


    [TestMethod]
    public async Task NavigationCancelsInFlightPageAndKeepsItDirty()
    {
        var source = new FakeChangeHintSource(RuntimeId);
        var delay = new FakeRefreshDelay();
        var endpoints = new FakeFrontendRefreshEndpointClient();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var canceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        endpoints.BeforeResult = async (_, cancellationToken) =>
        {
            entered.TrySetResult();
            try
            {
                await release.Task.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                canceled.TrySetResult();
                throw;
            }
        };
        var target = new FakeFrontendRefreshTarget(endpoints)
        {
            VisiblePages = [FrontendRefreshPage.Passwords]
        };
        await using var coordinator = CreateCoordinator(source, target, delay);
        coordinator.Start(target.VisiblePages, new FrontendChangeStreamStart(RuntimeId, 0, false));

        source.Publish(1, FrontendChangeScope.Passwords);
        await delay.WaitForScheduledCountAsync(1);
        delay.AdvanceAll();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));

        target.VisiblePages = [FrontendRefreshPage.UserProfile];
        coordinator.OnNavigationChanged(target.VisiblePages);
        await canceled.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.AreEqual(0, endpoints.CommittedCount);
        Assert.IsTrue(coordinator.IsDirty(FrontendRefreshPage.Passwords));
        Assert.IsFalse(coordinator.IsDirty(FrontendRefreshPage.UserProfile));
    }


    [TestMethod]
    public async Task ForeignUserHintDoesNotRefreshCurrentProfile()
    {
        var source = new FakeChangeHintSource(RuntimeId);
        var delay = new FakeRefreshDelay();
        var endpoints = new FakeFrontendRefreshEndpointClient();
        var currentUser = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var target = new FakeFrontendRefreshTarget(endpoints)
        {
            VisiblePages = [FrontendRefreshPage.UserProfile],
            CurrentAuthenticationToken = Guid.Parse("11111111-1111-1111-1111-111111111111"),
            CurrentUserId = currentUser
        };
        await using var coordinator = CreateCoordinator(source, target, delay);
        coordinator.OnAuthenticationChanged(target.CurrentAuthenticationToken, currentUser);
        coordinator.Start(target.VisiblePages, new FrontendChangeStreamStart(RuntimeId, 0, false));

        source.Publish(1, FrontendChangeScope.UserProfile,
            Guid.Parse("33333333-3333-3333-3333-333333333333"));
        await coordinator.WaitForIdleAsync();
        Assert.AreEqual(0, endpoints.Calls.Count);

        source.Publish(2, FrontendChangeScope.UserProfile, currentUser);
        await delay.WaitForScheduledCountAsync(1);
        delay.AdvanceAll();
        await endpoints.WaitForCallCountAsync(1);
        await coordinator.WaitForIdleAsync();

        Assert.AreEqual(FrontendRefreshPage.UserProfile, endpoints.Calls[0].Page);
    }


    [TestMethod]
    public async Task UnsafeEditorKeepsPageDirtyUntilItIsSafe()
    {
        var source = new FakeChangeHintSource(RuntimeId);
        var delay = new FakeRefreshDelay();
        var endpoints = new FakeFrontendRefreshEndpointClient();
        var target = new FakeFrontendRefreshTarget(endpoints)
        {
            VisiblePages = [FrontendRefreshPage.Passwords],
            CanRefresh = false,
            UnsavedText = "draft stays here"
        };
        await using var coordinator = CreateCoordinator(source, target, delay);
        coordinator.Start(target.VisiblePages, new FrontendChangeStreamStart(RuntimeId, 0, false));

        source.Publish(1, FrontendChangeScope.Passwords);
        await delay.WaitForScheduledCountAsync(1);
        delay.AdvanceAll();
        await coordinator.WaitForIdleAsync();
        Assert.IsTrue(coordinator.IsDirty(FrontendRefreshPage.Passwords));
        Assert.AreEqual(0, endpoints.Calls.Count);

        target.CanRefresh = true;
        coordinator.OnPageStateChanged();
        await delay.WaitForScheduledCountAsync(2);
        delay.AdvanceAll();
        await endpoints.WaitForCallCountAsync(1);
        await coordinator.WaitForIdleAsync();

        Assert.AreEqual("draft stays here", target.UnsavedText);
        Assert.IsFalse(coordinator.IsDirty(FrontendRefreshPage.Passwords));
    }


    [TestMethod]
    public async Task FailedQueryLeavesDirtyStateAndLaterRetryCanClearIt()
    {
        var source = new FakeChangeHintSource(RuntimeId);
        var delay = new FakeRefreshDelay();
        var endpoints = new FakeFrontendRefreshEndpointClient { Result = false };
        var target = new FakeFrontendRefreshTarget(endpoints)
        {
            VisiblePages = [FrontendRefreshPage.UserProfile]
        };
        await using var coordinator = CreateCoordinator(source, target, delay);
        coordinator.Start(target.VisiblePages, new FrontendChangeStreamStart(RuntimeId, 0, false));

        source.Publish(1, FrontendChangeScope.UserProfile);
        await delay.WaitForScheduledCountAsync(1);
        delay.AdvanceAll();
        await endpoints.WaitForCallCountAsync(1);
        await coordinator.WaitForIdleAsync();
        Assert.IsTrue(coordinator.IsDirty(FrontendRefreshPage.UserProfile));

        endpoints.Result = true;
        coordinator.OnPageStateChanged();
        await delay.WaitForScheduledCountAsync(2);
        delay.AdvanceAll();
        await endpoints.WaitForCallCountAsync(2);
        await coordinator.WaitForIdleAsync();
        Assert.IsFalse(coordinator.IsDirty(FrontendRefreshPage.UserProfile));
    }


    [TestMethod]
    public async Task FailedSessionRevalidationDoesNotBlockIndependentPages()
    {
        var source = new FakeChangeHintSource(RuntimeId);
        var delay = new FakeRefreshDelay();
        var endpoints = new FakeFrontendRefreshEndpointClient();
        var target = new FakeFrontendRefreshTarget(endpoints)
        {
            VisiblePages = Enum.GetValues<FrontendRefreshPage>(),
            FailRevalidation = true
        };
        await using var coordinator = CreateCoordinator(source, target, delay);
        coordinator.Start(target.VisiblePages, new FrontendChangeStreamStart(RuntimeId, 0, true));

        await delay.WaitForScheduledCountAsync(1);
        delay.AdvanceAll();
        await endpoints.WaitForCallCountAsync(7);
        await coordinator.WaitForIdleAsync();

        Assert.AreEqual(Enum.GetValues<FrontendRefreshPage>().Length, endpoints.Calls.Count);
        Assert.IsFalse(coordinator.IsDirty(FrontendRefreshPage.Passwords));
        Assert.IsTrue(coordinator.IsDirty(FrontendRefreshPage.AuthenticationSessions));
    }


    [TestMethod]
    public async Task NewEventDuringRefreshSchedulesOnePendingRerun()
    {
        var source = new FakeChangeHintSource(RuntimeId);
        var delay = new FakeRefreshDelay();
        var endpoints = new FakeFrontendRefreshEndpointClient();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var rerunEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseRerun = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        endpoints.BeforeResult = async (call, cancellationToken) =>
        {
            if (call.Index == 1)
            {
                entered.TrySetResult();
                await release.Task.WaitAsync(cancellationToken);
            }
            else if (call.Index == 2)
            {
                rerunEntered.TrySetResult();
                await releaseRerun.Task.WaitAsync(cancellationToken);
            }
        };
        var target = new FakeFrontendRefreshTarget(endpoints)
        {
            VisiblePages = [FrontendRefreshPage.Passwords]
        };
        await using var coordinator = CreateCoordinator(source, target, delay);
        coordinator.Start(target.VisiblePages, new FrontendChangeStreamStart(RuntimeId, 0, false));

        source.Publish(1, FrontendChangeScope.Passwords);
        await delay.WaitForScheduledCountAsync(1);
        delay.AdvanceAll();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));

        source.Publish(2, FrontendChangeScope.Passwords);
        await delay.WaitForScheduledCountAsync(2);
        delay.AdvanceAll();
        release.TrySetResult();
        await rerunEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.IsTrue(coordinator.IsDirty(FrontendRefreshPage.Passwords));
        releaseRerun.TrySetResult();
        await coordinator.WaitForIdleAsync();

        Assert.IsFalse(coordinator.IsDirty(FrontendRefreshPage.Passwords));
        Assert.AreEqual(1, endpoints.MaximumConcurrentCalls);
    }


    [TestMethod]
    public async Task RuntimeChangeCancelsOldGenerationAndRefreshesAllVisiblePages()
    {
        var source = new FakeChangeHintSource(RuntimeId);
        var delay = new FakeRefreshDelay();
        var endpoints = new FakeFrontendRefreshEndpointClient();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var oldRequestCancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        endpoints.BeforeResult = async (call, cancellationToken) =>
        {
            if (call.Index == 1)
            {
                entered.TrySetResult();
                try
                {
                    await release.Task.WaitAsync(cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    oldRequestCancelled.TrySetResult();
                    throw;
                }
            }
        };
        var target = new FakeFrontendRefreshTarget(endpoints)
        {
            VisiblePages = Enum.GetValues<FrontendRefreshPage>()
        };
        await using var coordinator = CreateCoordinator(source, target, delay);
        coordinator.Start(target.VisiblePages, new FrontendChangeStreamStart(RuntimeId, 0, false));

        source.Publish(1, FrontendChangeScope.Passwords);
        await delay.WaitForScheduledCountAsync(1);
        delay.AdvanceAll();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));

        var replacementRuntime = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        source.PublishMarker(0, replacementRuntime);
        await delay.WaitForScheduledCountAsync(2);
        await oldRequestCancelled.Task.WaitAsync(TimeSpan.FromSeconds(2));
        // The cancellation callback runs before the fake endpoint and coordinator batch
        // have completed their finally blocks. Retire that generation before releasing
        // the replacement debounce so this test has one deterministic handoff barrier.
        await endpoints.WaitForCompletedCallCountAsync(1);
        release.TrySetResult();
        delay.AdvanceAll();
        await endpoints.WaitForCallCountAsync(8);
        await endpoints.WaitForCompletedCallCountAsync(8);
        // Wait for the coordinator to drain the replacement generation before checking its calls.
        try
        {
            await coordinator.WaitForIdleAsync().WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch (TimeoutException)
        {
            var dirtyPages = Enum.GetValues<FrontendRefreshPage>()
                .Where(coordinator.IsDirty)
                .Select(page => $"{page}:{coordinator.DirtyScopes(page)}");
            throw new AssertFailedException(
                $"Refresh calls completed, but the coordinator did not become idle. " +
                $"Calls={endpoints.Calls.Count}, completed={endpoints.CompletedCount}, " +
                $"dirty=[{string.Join(", ", dirtyPages)}].");
        }

        Assert.AreEqual(8, endpoints.Calls.Count, "The cancelled request must be followed by all seven visible page refreshes.");
        Assert.AreEqual(7, endpoints.CommittedCount);
        Assert.AreEqual(1, target.RevalidationCount, "A replacement runtime marker must revalidate session state once.");
        Assert.AreEqual(1, endpoints.MaximumConcurrentCalls);
        Assert.AreEqual(
            Enum.GetValues<FrontendRefreshPage>().Length,
            endpoints.Calls.Skip(1).Select(call => call.Page).Distinct().Count());
    }


    [TestMethod]
    public async Task AuthenticationGenerationChangeDiscardsInFlightResult()
    {
        var source = new FakeChangeHintSource(RuntimeId);
        var delay = new FakeRefreshDelay();
        var endpoints = new FakeFrontendRefreshEndpointClient();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        endpoints.BeforeResult = async (_, cancellationToken) =>
        {
            entered.TrySetResult();
            await release.Task.WaitAsync(cancellationToken);
        };
        var target = new FakeFrontendRefreshTarget(endpoints)
        {
            VisiblePages = [FrontendRefreshPage.Passwords],
            CurrentAuthenticationToken = Guid.Parse("11111111-1111-1111-1111-111111111111"),
            CurrentUserId = Guid.Parse("22222222-2222-2222-2222-222222222222")
        };
        await using var coordinator = CreateCoordinator(source, target, delay);
        coordinator.OnAuthenticationChanged(target.CurrentAuthenticationToken, target.CurrentUserId);
        coordinator.Start(target.VisiblePages, new FrontendChangeStreamStart(RuntimeId, 0, false));

        source.Publish(1, FrontendChangeScope.Passwords);
        await delay.WaitForScheduledCountAsync(1);
        delay.AdvanceAll();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        target.CurrentAuthenticationToken = Guid.Parse("33333333-3333-3333-3333-333333333333");
        target.CurrentUserId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        coordinator.OnAuthenticationChanged(target.CurrentAuthenticationToken, target.CurrentUserId);
        release.TrySetResult();
        await coordinator.WaitForIdleAsync();

        Assert.AreEqual(0, endpoints.CommittedCount);
        Assert.IsFalse(coordinator.IsDirty(FrontendRefreshPage.Passwords));
    }


    [TestMethod]
    public async Task DisposalAfterDebounceCompletionDoesNotLeaveCompletedWorkInIdleWait()
    {
        var source = new FakeChangeHintSource(RuntimeId);
        var delay = new CompletingAfterCancellationDelay();
        var endpoints = new FakeFrontendRefreshEndpointClient();
        var target = new FakeFrontendRefreshTarget(endpoints)
        {
            VisiblePages = [FrontendRefreshPage.Passwords]
        };
        var coordinator = new FrontendRefreshCoordinator(source, target, target.Dispatcher, delay);
        try
        {
            coordinator.Start(target.VisiblePages, new FrontendChangeStreamStart(RuntimeId, 0, false));
            source.Publish(1, FrontendChangeScope.Passwords);
            await delay.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2));

            // Model a timer completion that has already won its race with cancellation,
            // while the coordinator has not yet resumed its debounce continuation.
            coordinator.Deactivate();
            delay.Complete.TrySetResult();
            await coordinator.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await Task.Run(() => coordinator.WaitForIdleAsync(timeout.Token)).WaitAsync(TimeSpan.FromSeconds(3));

            Assert.AreEqual(0, endpoints.Calls.Count);
            Assert.IsTrue(coordinator.IsDisposed);
        }
        finally
        {
            delay.Complete.TrySetResult();
            await coordinator.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        }
    }


    [TestMethod]
    public async Task DisposalCancelsQueuedAndInFlightDelivery()
    {
        var source = new FakeChangeHintSource(RuntimeId);
        var delay = new FakeRefreshDelay();
        var endpoints = new FakeFrontendRefreshEndpointClient();
        var target = new FakeFrontendRefreshTarget(endpoints)
        {
            VisiblePages = [FrontendRefreshPage.Passwords]
        };
        var coordinator = CreateCoordinator(source, target, delay);
        coordinator.Start(target.VisiblePages, new FrontendChangeStreamStart(RuntimeId, 0, false));
        source.Publish(1, FrontendChangeScope.Passwords);
        await delay.WaitForScheduledCountAsync(1);

        await coordinator.DisposeAsync();
        delay.AdvanceAll();
        source.Publish(2, FrontendChangeScope.Passwords);

        Assert.AreEqual(0, endpoints.Calls.Count);
        Assert.IsTrue(coordinator.IsDisposed);

        var activeSource = new FakeChangeHintSource(RuntimeId);
        var activeDelay = new FakeRefreshDelay();
        var activeEndpoints = new FakeFrontendRefreshEndpointClient();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        activeEndpoints.BeforeResult = async (_, cancellationToken) =>
        {
            entered.TrySetResult();
            await release.Task.WaitAsync(cancellationToken);
        };
        var activeTarget = new FakeFrontendRefreshTarget(activeEndpoints)
        {
            VisiblePages = [FrontendRefreshPage.Passwords]
        };
        var activeCoordinator = CreateCoordinator(activeSource, activeTarget, activeDelay);
        activeCoordinator.Start(activeTarget.VisiblePages, new FrontendChangeStreamStart(RuntimeId, 0, false));
        activeSource.Publish(1, FrontendChangeScope.Passwords);
        await activeDelay.WaitForScheduledCountAsync(1);
        activeDelay.AdvanceAll();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await activeCoordinator.DisposeAsync();

        Assert.AreEqual(0, activeEndpoints.CommittedCount);
    }


    private static FrontendRefreshCoordinator CreateCoordinator(
        FakeChangeHintSource source,
        FakeFrontendRefreshTarget target,
        FakeRefreshDelay delay) =>
        new(source, target, target.Dispatcher, delay, TimeSpan.FromMilliseconds(200));
}
