using PasswordManagerLocal.Android.Runtime.Attachments;
using PasswordManagerLocal.Android.Runtime.BackgroundSync;
using PasswordManagerLocal.Android.Runtime.ForegroundService;
using static PasswordManagerLocal.Common.Tests.AndroidRuntime.AndroidRuntimeServiceHostFixture;

namespace PasswordManagerLocal.Common.Tests.AndroidRuntime;

[TestClass]
public sealed class AndroidRuntimeAttachmentTests
{
    [TestMethod]
    public async Task ActivityReopenReusesBackgroundOwnedRuntimeWithFreshAdapter()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        await host.RestoreBackgroundStateAsync();
        var first = await host.AttachInteractiveClientAsync();
        await first.DisposeAsync();

        var second = await host.AttachInteractiveClientAsync();

        Assert.AreEqual(1, fixture.Factory.CreateCalls);
        Assert.AreEqual(
            BackendLifetimeReason.InteractiveUi | BackendLifetimeReason.BackgroundSync,
            fixture.Coordinator.ActiveReasons);
        Assert.IsInstanceOfType<AndroidAttachmentAuthorizedEndpoints>(await second.GetEndpointsAsync());
        await second.DisposeAsync();
    }


    [TestMethod]
    public async Task InteractiveAttachmentPreservesForegroundFailureCategoryWhileRemainingUsable()
    {
        using var fixture = Create(backgroundEnabled: true);
        fixture.Platform.ForegroundEntryResult = new AndroidForegroundEntryResult(
            IsForegroundEntered: false,
            AndroidNotificationAvailability.ChannelDisabled,
            AndroidForegroundEntryFailureKind.ForegroundStartRejected,
            RequiresUserAction: true,
            "Foreground start rejected.");
        await using var host = fixture.Host;

        await using var client = await host.AttachInteractiveClientAsync();
        var state = await host.GetBackgroundStateFromAttachmentAsync(client);

        Assert.IsTrue(state.IsEnabled);
        Assert.IsTrue(state.IsDegraded);
        Assert.AreEqual(AndroidBackgroundSyncFailureKind.ForegroundService, state.FailureKind);
        Assert.AreEqual(AndroidServiceStartPhase.ForegroundStartRejected, state.ServiceStartPhase);
        Assert.AreEqual(AndroidNotificationAvailability.ChannelDisabled, state.NotificationAvailability);
        Assert.IsTrue(state.RequiresUserAction);
        Assert.IsFalse(state.IsBackgroundLeaseActive);
        Assert.AreEqual(BackendLifetimeReason.InteractiveUi, fixture.Coordinator.ActiveReasons);
        Assert.IsTrue(host.Snapshot.HasInteractiveAttachment);
    }


    [TestMethod]
    public async Task InteractiveDetachPreservesBackgroundRuntime()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        var client = await host.AttachInteractiveClientAsync();

        Assert.AreEqual(
            BackendLifetimeReason.InteractiveUi | BackendLifetimeReason.BackgroundSync,
            fixture.Coordinator.ActiveReasons);

        await client.DisposeAsync();

        Assert.AreEqual(BackendLifetimeReason.BackgroundSync, fixture.Coordinator.ActiveReasons);
        Assert.AreEqual(0, fixture.Runtime.DisposeCalls);
        Assert.IsTrue(host.Snapshot.HasRuntimeComposition);
    }


    [TestMethod]
    public async Task InteractiveDetachWithoutBackgroundStopsAndDisposesRuntime()
    {
        using var fixture = Create(backgroundEnabled: false);
        await using var host = fixture.Host;
        var client = await host.AttachInteractiveClientAsync();

        await client.DisposeAsync();

        Assert.AreEqual(BackendLifetimeReason.None, fixture.Coordinator.ActiveReasons);
        Assert.AreEqual(1, fixture.Runtime.StopCalls);
        Assert.AreEqual(1, fixture.Runtime.DisposeCalls);
        Assert.IsFalse(host.Snapshot.HasRuntimeComposition);
        Assert.AreEqual(1, fixture.Platform.RequestStopCalls);
    }


    [TestMethod]
    public async Task ConcurrentInteractiveAttachmentUsesLastAttachmentWinsPolicy()
    {
        using var fixture = Create(backgroundEnabled: false);
        await using var host = fixture.Host;
        var first = await host.AttachInteractiveClientAsync();

        var second = await host.AttachInteractiveClientAsync();

        Assert.Throws<ObjectDisposedException>(() => _ = first.Snapshot);
        Assert.AreEqual(1, fixture.Factory.CreateCalls);
        Assert.AreEqual(BackendLifetimeReason.InteractiveUi, fixture.Coordinator.ActiveReasons);
        Assert.IsInstanceOfType<AndroidAttachmentAuthorizedEndpoints>(await second.GetEndpointsAsync());
        await first.DisposeAsync();
        await second.DisposeAsync();
    }


    [TestMethod]
    public async Task InteractiveAttachmentDoesNotReadSettingsBeforeSecureStorageIsAvailable()
    {
        using var fixture = Create(backgroundEnabled: true, secureStorageAvailable: false);
        await using var host = fixture.Host;

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.AttachInteractiveClientAsync());

        Assert.AreEqual(0, fixture.Settings.ReadCalls);
        Assert.AreEqual(0, fixture.Settings.WriteCalls);
        Assert.AreEqual(0, fixture.Factory.CreateCalls);
        Assert.IsFalse(host.Snapshot.HasInteractiveAttachment);
    }


    [TestMethod]
    public async Task CurrentAttachmentCanChangeBackgroundSetting()
    {
        using var fixture = Create(backgroundEnabled: false);
        await using var host = fixture.Host;
        var client = await host.AttachInteractiveClientAsync();

        var state = await host.SetBackgroundEnabledFromAttachmentAsync(client, true);

        Assert.IsTrue(state.IsEnabled);
        Assert.AreEqual(AndroidBackgroundSyncFailureKind.None, state.FailureKind);
        Assert.AreEqual(1, fixture.Settings.WriteCalls);
        Assert.AreEqual(
            BackendLifetimeReason.InteractiveUi | BackendLifetimeReason.BackgroundSync,
            fixture.Coordinator.ActiveReasons);
        await client.DisposeAsync();
    }


    [TestMethod]
    public async Task SupersededAttachmentCannotEnableBackgroundBeforeAnyEffects()
    {
        using var fixture = Create(backgroundEnabled: false);
        await using var host = fixture.Host;
        var first = await host.AttachInteractiveClientAsync();
        var second = await host.AttachInteractiveClientAsync();
        var writeCalls = fixture.Settings.WriteCalls;
        var foregroundCalls = fixture.Platform.EnterForegroundCalls;

        var state = await host.SetBackgroundEnabledFromAttachmentAsync(first, true);

        Assert.AreEqual(AndroidBackgroundSyncFailureKind.AttachmentAuthority, state.FailureKind);
        Assert.IsFalse(fixture.Settings.Current.IsEnabled);
        Assert.AreEqual(writeCalls, fixture.Settings.WriteCalls);
        Assert.AreEqual(foregroundCalls, fixture.Platform.EnterForegroundCalls);
        Assert.AreEqual(BackendLifetimeReason.InteractiveUi, fixture.Coordinator.ActiveReasons);
        await second.DisposeAsync();
    }


    [TestMethod]
    public async Task SupersededAttachmentCannotDisableExistingBackgroundLease()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        var first = await host.AttachInteractiveClientAsync();
        var second = await host.AttachInteractiveClientAsync();
        var writeCalls = fixture.Settings.WriteCalls;
        var exitCalls = fixture.Platform.ExitForegroundCalls;

        var state = await host.SetBackgroundEnabledFromAttachmentAsync(first, false);

        Assert.AreEqual(AndroidBackgroundSyncFailureKind.AttachmentAuthority, state.FailureKind);
        Assert.IsTrue(fixture.Settings.Current.IsEnabled);
        Assert.AreEqual(writeCalls, fixture.Settings.WriteCalls);
        Assert.AreEqual(exitCalls, fixture.Platform.ExitForegroundCalls);
        Assert.AreEqual(
            BackendLifetimeReason.InteractiveUi | BackendLifetimeReason.BackgroundSync,
            fixture.Coordinator.ActiveReasons);
        await second.DisposeAsync();
    }


    [TestMethod]
    public async Task DisposedAttachmentCannotChangeBackgroundSetting()
    {
        using var fixture = Create(backgroundEnabled: false);
        await using var host = fixture.Host;
        var client = await host.AttachInteractiveClientAsync();
        await client.DisposeAsync();
        var writeCalls = fixture.Settings.WriteCalls;

        var state = await host.SetBackgroundEnabledFromAttachmentAsync(client, true);

        Assert.AreEqual(AndroidBackgroundSyncFailureKind.AttachmentAuthority, state.FailureKind);
        Assert.AreEqual(writeCalls, fixture.Settings.WriteCalls);
        Assert.IsFalse(fixture.Settings.Current.IsEnabled);
    }


    [TestMethod]
    public async Task ClosingAttachmentRejectsMutationBeforePersistence()
    {
        using var fixture = Create(backgroundEnabled: false);
        await using var host = fixture.Host;
        var client = await host.AttachInteractiveClientAsync();
        var disposeEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var disposeRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Runtime.InteractiveSessionDisposeEntered = disposeEntered;
        fixture.Runtime.InteractiveSessionDisposeRelease = disposeRelease.Task;
        var writeCalls = fixture.Settings.WriteCalls;

        var disposeTask = client.DisposeAsync().AsTask();
        await disposeEntered.Task;
        var mutationTask = host.SetBackgroundEnabledFromAttachmentAsync(client, true);
        disposeRelease.TrySetResult();

        await disposeTask;
        var state = await mutationTask;
        Assert.AreEqual(AndroidBackgroundSyncFailureKind.AttachmentAuthority, state.FailureKind);
        Assert.AreEqual(writeCalls, fixture.Settings.WriteCalls);
    }


    [TestMethod]
    public async Task ConcurrentReplacementLeavesExactlyOneAuthoritativeAttachment()
    {
        using var fixture = Create(backgroundEnabled: false);
        await using var host = fixture.Host;
        var first = await host.AttachInteractiveClientAsync();
        var disposeEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var disposeRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Runtime.InteractiveSessionDisposeEntered = disposeEntered;
        fixture.Runtime.InteractiveSessionDisposeRelease = disposeRelease.Task;

        var secondTask = host.AttachInteractiveClientAsync();
        await disposeEntered.Task;
        var thirdTask = host.AttachInteractiveClientAsync();
        disposeRelease.TrySetResult();
        var second = await secondTask;
        var third = await thirdTask;

        var firstResult = await host.SetBackgroundEnabledFromAttachmentAsync(first, true);
        var secondResult = await host.SetBackgroundEnabledFromAttachmentAsync(second, true);
        var thirdResult = await host.SetBackgroundEnabledFromAttachmentAsync(third, true);

        Assert.AreEqual(AndroidBackgroundSyncFailureKind.AttachmentAuthority, firstResult.FailureKind);
        Assert.AreEqual(AndroidBackgroundSyncFailureKind.AttachmentAuthority, secondResult.FailureKind);
        Assert.AreEqual(AndroidBackgroundSyncFailureKind.None, thirdResult.FailureKind);
        Assert.IsTrue(fixture.Settings.Current.IsEnabled);
        await third.DisposeAsync();
    }


    [TestMethod]
    public async Task SupersededEndpointProxyRejectsEveryLaterInvocation()
    {
        using var fixture = Create(backgroundEnabled: false);
        await using var host = fixture.Host;
        var first = await host.AttachInteractiveClientAsync();
        var staleEndpoints = await first.GetEndpointsAsync();

        var second = await host.AttachInteractiveClientAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => staleEndpoints.GetLocalDeviceInfoAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => staleEndpoints.StartDeviceEnrollmentAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => staleEndpoints.AddDeviceByCodeAsync(Guid.NewGuid(), "stale-code"));
        Assert.IsInstanceOfType<AndroidAttachmentAuthorizedEndpoints>(
            await second.GetEndpointsAsync());
        await first.DisposeAsync();
        await second.DisposeAsync();
    }


    [TestMethod]
    public async Task LateOldDetachCannotReleaseNewInteractiveAuthority()
    {
        using var fixture = Create(backgroundEnabled: false);
        await using var host = fixture.Host;
        var first = await host.AttachInteractiveClientAsync();
        var second = await host.AttachInteractiveClientAsync();

        await first.DisposeAsync();

        Assert.IsTrue(host.Snapshot.HasInteractiveAttachment);
        Assert.AreEqual(BackendLifetimeReason.InteractiveUi, fixture.Coordinator.ActiveReasons);
        Assert.IsInstanceOfType<AndroidAttachmentAuthorizedEndpoints>(
            await second.GetEndpointsAsync());
        await second.DisposeAsync();
    }
}
