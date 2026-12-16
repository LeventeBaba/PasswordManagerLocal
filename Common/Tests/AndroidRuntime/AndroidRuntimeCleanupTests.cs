using PasswordManagerLocal.Android.Runtime.BackgroundSync;
using static PasswordManagerLocal.Common.Tests.AndroidRuntime.AndroidRuntimeServiceHostFixture;

namespace PasswordManagerLocal.Common.Tests.AndroidRuntime;

[TestClass]
public sealed class AndroidRuntimeCleanupTests
{
    [TestMethod]
    public async Task StopFailureStillAttemptsCompositionDisposalAndServiceStop()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        await host.RestoreBackgroundStateAsync();
        fixture.Runtime.StopFailure = new IOException("runtime stop failed");

        var state = await host.SetBackgroundEnabledFromServiceAsync(false);

        Assert.IsFalse(state.IsEnabled);
        Assert.IsTrue(state.IsDegraded);
        Assert.AreEqual(AndroidBackgroundSyncFailureKind.Shutdown, state.FailureKind);
        Assert.AreEqual(BackendLifetimeReason.None, fixture.Coordinator.ActiveReasons);
        Assert.AreEqual(1, fixture.Runtime.DisposeCalls);
        Assert.IsFalse(host.Snapshot.HasRuntimeComposition);
        Assert.IsFalse(fixture.Platform.IsForeground);
        Assert.IsFalse(fixture.Platform.IsServiceStarted);
    }


    [TestMethod]
    public async Task ServiceDestructionCleanupDoesNotInvokeDestroyedServiceController()
    {
        using var fixture = Create(backgroundEnabled: true);
        var host = fixture.Host;
        await host.RestoreBackgroundStateAsync();
        fixture.Platform.ExitForeground();
        var exitCallsBeforeCleanup = fixture.Platform.ExitForegroundCalls;
        var stopCallsBeforeCleanup = fixture.Platform.RequestStopCalls;

        await host.DisposeRuntimeResourcesAsync();

        Assert.IsTrue(host.Snapshot.IsDisposed);
        Assert.AreEqual(exitCallsBeforeCleanup, fixture.Platform.ExitForegroundCalls);
        Assert.AreEqual(stopCallsBeforeCleanup, fixture.Platform.RequestStopCalls);
        Assert.AreEqual(BackendLifetimeReason.None, fixture.Coordinator.ActiveReasons);
        Assert.AreEqual(1, fixture.Runtime.DisposeCalls);
    }


    [TestMethod]
    public async Task RepeatedDisposalDisposesRuntimeExactlyOnce()
    {
        using var fixture = Create(backgroundEnabled: false);
        var client = await fixture.Host.AttachInteractiveClientAsync();
        await client.DisposeAsync();

        await fixture.Host.DisposeAsync();
        await fixture.Host.DisposeAsync();

        Assert.AreEqual(1, fixture.Runtime.DisposeCalls);
        Assert.IsTrue(fixture.Host.Snapshot.IsDisposed);
    }


    [TestMethod]
    public async Task CleanupFailureWithSuccessfulRecoveryKeepsBackgroundRuntimeSafe()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        var client = await host.AttachInteractiveClientAsync();
        fixture.Runtime.InteractiveSessionDisposeFailure = new IOException("interactive cleanup failed");

        await client.DisposeAsync();

        Assert.IsFalse(host.Snapshot.IsRuntimeUnsafe);
        Assert.IsTrue(host.Snapshot.HasBackgroundLease);
        Assert.AreEqual(BackendLifetimeReason.BackgroundSync, fixture.Coordinator.ActiveReasons);
        Assert.IsTrue(fixture.Platform.IsForeground);
        Assert.AreEqual(0, fixture.Platform.RequestProcessTerminationCalls);
    }


    [TestMethod]
    public async Task CleanupAndRecoveryFailureFailClosedWithBackgroundActive()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        var client = await host.AttachInteractiveClientAsync();
        fixture.Runtime.InteractiveSessionDisposeFailure = new IOException("interactive cleanup failed");
        fixture.Runtime.StopFailure = new IOException("runtime recovery failed");

        await Assert.ThrowsAsync<Exception>(async () => await client.DisposeAsync());
        var state = await host.GetBackgroundStateAsync();

        Assert.IsTrue(host.Snapshot.IsRuntimeUnsafe);
        Assert.IsFalse(host.Snapshot.AcceptsInteractiveAttachments);
        Assert.IsFalse(host.Snapshot.HasBackgroundLease);
        Assert.IsFalse(host.Snapshot.HasRuntimeComposition);
        Assert.AreEqual(BackendLifetimeReason.None, fixture.Coordinator.ActiveReasons);
        Assert.AreEqual(AndroidBackgroundSyncFailureKind.RuntimeUnsafe, state.FailureKind);
        Assert.IsTrue(state.RequiresProcessRestart);
        Assert.IsTrue(fixture.Settings.Current.IsEnabled);
        Assert.IsFalse(fixture.Platform.IsForeground);
        Assert.IsFalse(fixture.Platform.IsServiceStarted);
        Assert.AreEqual(1, fixture.Platform.RequestProcessTerminationCalls);
    }


    [TestMethod]
    public async Task UnsafeCleanupDuringReplacementRejectsReplacementAttachment()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        _ = await host.AttachInteractiveClientAsync();
        fixture.Runtime.InteractiveSessionDisposeFailure = new IOException("interactive cleanup failed");
        fixture.Runtime.StopFailure = new IOException("runtime recovery failed");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.AttachInteractiveClientAsync());

        Assert.IsTrue(host.Snapshot.IsRuntimeUnsafe);
        Assert.IsFalse(host.Snapshot.HasInteractiveAttachment);
        Assert.AreEqual(1, fixture.Factory.CreateCalls);
    }


    [TestMethod]
    public async Task UnsafeCleanupWhileServiceStopsDisposesRuntimeExactlyOnce()
    {
        using var fixture = Create(backgroundEnabled: true);
        var host = fixture.Host;
        var client = await host.AttachInteractiveClientAsync();
        var disposeEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var disposeRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Runtime.InteractiveSessionDisposeEntered = disposeEntered;
        fixture.Runtime.InteractiveSessionDisposeRelease = disposeRelease.Task;
        fixture.Runtime.InteractiveSessionDisposeFailure = new IOException("interactive cleanup failed");
        fixture.Runtime.StopFailure = new IOException("runtime recovery failed");

        var clientDisposeTask = client.DisposeAsync().AsTask();
        await disposeEntered.Task;
        var hostDisposeTask = host.DisposeAsync().AsTask();
        disposeRelease.TrySetResult();
        try
        {
            await clientDisposeTask;
        }
        catch
        {
        }
        await hostDisposeTask;

        Assert.AreEqual(1, fixture.Runtime.DisposeCalls);
        Assert.AreEqual(1, fixture.Platform.RequestProcessTerminationCalls);
        Assert.IsTrue(host.Snapshot.IsDisposed);
    }


    [TestMethod]
    public async Task SuppressedAttachmentCleanupExceptionStillLeavesHostFailClosed()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        var client = await host.AttachInteractiveClientAsync();
        fixture.Runtime.InteractiveSessionDisposeFailure = new IOException("interactive cleanup failed");
        fixture.Runtime.StopFailure = new IOException("runtime recovery failed");

        try
        {
            await client.DisposeAsync();
        }
        catch
        {
        }

        Assert.IsTrue(host.Snapshot.IsRuntimeUnsafe);
        Assert.IsFalse(host.Snapshot.HasBackgroundLease);
        Assert.AreEqual(1, fixture.Platform.RequestProcessTerminationCalls);
    }


    [TestMethod]
    public async Task UnsafeProcessDoesNotRecreateRuntimeButFreshProcessCanRestoreSetting()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        var client = await host.AttachInteractiveClientAsync();
        fixture.Runtime.InteractiveSessionDisposeFailure = new IOException("interactive cleanup failed");
        fixture.Runtime.StopFailure = new IOException("runtime recovery failed");
        try
        {
            await client.DisposeAsync();
        }
        catch
        {
        }

        await host.RestoreBackgroundStateAsync();
        Assert.AreEqual(1, fixture.Factory.CreateCalls);
        Assert.IsTrue(fixture.Settings.Current.IsEnabled);

        using var freshFixture = Create(backgroundEnabled: fixture.Settings.Current.IsEnabled);
        await using var freshHost = freshFixture.Host;
        await freshHost.RestoreBackgroundStateAsync();

        Assert.AreEqual(1, freshFixture.Factory.CreateCalls);
        Assert.IsTrue(freshHost.Snapshot.HasBackgroundLease);
        Assert.IsFalse(freshHost.Snapshot.IsRuntimeUnsafe);
    }


    [TestMethod]
    public async Task BackgroundDisableOverlappingUnsafeCleanupHasNoEffectsAfterAdmissionCloses()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        var client = await host.AttachInteractiveClientAsync();
        var disposeEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var disposeRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Runtime.InteractiveSessionDisposeEntered = disposeEntered;
        fixture.Runtime.InteractiveSessionDisposeRelease = disposeRelease.Task;
        fixture.Runtime.InteractiveSessionDisposeFailure = new IOException("interactive cleanup failed");
        fixture.Runtime.StopFailure = new IOException("runtime recovery failed");
        var writeCalls = fixture.Settings.WriteCalls;

        var disposeTask = client.DisposeAsync().AsTask();
        await disposeEntered.Task;
        var disableTask = host.SetBackgroundEnabledFromAttachmentAsync(client, false);
        disposeRelease.TrySetResult();
        try
        {
            await disposeTask;
        }
        catch
        {
        }

        var state = await disableTask;
        Assert.AreEqual(AndroidBackgroundSyncFailureKind.RuntimeUnsafe, state.FailureKind);
        Assert.AreEqual(writeCalls, fixture.Settings.WriteCalls);
        Assert.IsTrue(fixture.Settings.Current.IsEnabled);
        Assert.IsFalse(host.Snapshot.HasBackgroundLease);
        Assert.AreEqual(1, fixture.Platform.RequestProcessTerminationCalls);
    }


    [TestMethod]
    public async Task RepeatedAttachmentDisposalReleasesInteractiveOwnershipExactlyOnce()
    {
        using var fixture = Create(backgroundEnabled: false);
        await using var host = fixture.Host;
        var client = await host.AttachInteractiveClientAsync();

        await client.DisposeAsync();
        await client.DisposeAsync();

        Assert.AreEqual(1, fixture.Runtime.ClosedInteractiveSessionCalls);
        Assert.AreEqual(1, fixture.Runtime.StopCalls);
        Assert.AreEqual(1, fixture.Runtime.DisposeCalls);
        Assert.AreEqual(BackendLifetimeReason.None, fixture.Coordinator.ActiveReasons);
    }


    [TestMethod]
    public async Task RuntimeUnsafeRejectsEndpointProxyAfterCleanup()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        var client = await host.AttachInteractiveClientAsync();
        var endpoints = await client.GetEndpointsAsync();
        fixture.Runtime.InteractiveSessionDisposeFailure = new IOException("interactive cleanup failed");
        fixture.Runtime.StopFailure = new IOException("runtime recovery failed");

        try
        {
            await client.DisposeAsync();
        }
        catch
        {
        }

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => endpoints.GetLocalDeviceInfoAsync());
        Assert.IsTrue(host.Snapshot.IsRuntimeUnsafe);
        Assert.IsFalse(host.Snapshot.AcceptsInteractiveAttachments);
    }
}
