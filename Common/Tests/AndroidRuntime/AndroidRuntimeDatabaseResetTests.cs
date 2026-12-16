using PasswordManagerLocal.Android.Runtime.Attachments;
using PasswordManagerLocal.Android.Runtime.BackgroundSync;
using PasswordManagerLocal.Android.Runtime.ForegroundService;
using PasswordManagerLocal.Common.Core.Exceptions.Database;
using static PasswordManagerLocal.Common.Tests.AndroidRuntime.AndroidRuntimeServiceHostFixture;

namespace PasswordManagerLocal.Common.Tests.AndroidRuntime;

[TestClass]
public sealed class AndroidRuntimeDatabaseResetTests
{
    [TestMethod]
    public async Task DatabaseResetRestoresInteractiveAndBackgroundLeases()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        var client = await host.AttachInteractiveClientAsync();

        await client.ResetDatabaseAndRestartAsync();

        Assert.AreEqual(1, fixture.Runtime.ResetCalls);
        Assert.AreEqual(
            BackendLifetimeReason.InteractiveUi | BackendLifetimeReason.BackgroundSync,
            fixture.Coordinator.ActiveReasons);
        Assert.IsInstanceOfType<AndroidAttachmentAuthorizedEndpoints>(await client.GetEndpointsAsync());
        await client.DisposeAsync();
    }


    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public async Task DatabaseRecoveryFailureKeepsResetCapableRecoveryAttachment(int failureCase)
    {
        using var fixture = Create(backgroundEnabled: false);
        DatabaseRecoveryRequiredException recoveryFailure = failureCase switch
        {
            0 => new DatabaseVersionNotSupportedException(99, 1, 1),
            1 => new DatabaseConfigurationInvalidException(),
            2 => new DatabaseKeyUnavailableException(),
            _ => new DatabaseUnreadableException()
        };
        fixture.Runtime.StartupFailure = recoveryFailure;
        fixture.Runtime.BeforeReset = () => fixture.Runtime.StartupFailure = null;
        await using var host = fixture.Host;

        var client = await host.AttachInteractiveClientAsync();

        Assert.AreEqual(
            AndroidInteractiveAttachmentState.DatabaseRecovery,
            client.AttachmentState);
        await Assert.ThrowsAsync<DatabaseRecoveryRequiredException>(
            () => client.ConnectAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => client.GetEndpointsAsync());

        await client.ResetDatabaseAndRestartAsync();

        Assert.AreEqual(AndroidInteractiveAttachmentState.Active, client.AttachmentState);
        Assert.AreEqual(1, fixture.Runtime.ResetCalls);
        Assert.IsInstanceOfType<AndroidAttachmentAuthorizedEndpoints>(
            await client.GetEndpointsAsync());
        await client.DisposeAsync();
    }


    [TestMethod]
    public async Task DatabaseResetReestablishesForegroundBeforeRestoringEnabledBackgroundLease()
    {
        using var fixture = Create(backgroundEnabled: true);
        fixture.Platform.ForegroundEntryResult = new AndroidForegroundEntryResult(
            IsForegroundEntered: false,
            AndroidNotificationAvailability.ChannelDisabled,
            AndroidForegroundEntryFailureKind.ForegroundStartRejected,
            RequiresUserAction: true,
            "Foreground start rejected.");
        await using var host = fixture.Host;
        var client = await host.AttachInteractiveClientAsync();

        Assert.IsFalse(host.Snapshot.IsForeground);
        Assert.IsFalse(host.Snapshot.HasBackgroundLease);
        fixture.Platform.ForegroundEntryResult = null;

        await client.ResetDatabaseAndRestartAsync();

        Assert.IsTrue(host.Snapshot.IsForeground);
        Assert.IsTrue(host.Snapshot.HasBackgroundLease);
        Assert.AreEqual(2, fixture.Platform.EnterForegroundCalls);
        Assert.AreEqual(
            BackendLifetimeReason.InteractiveUi | BackendLifetimeReason.BackgroundSync,
            fixture.Coordinator.ActiveReasons);
        await client.DisposeAsync();
    }


    [TestMethod]
    public async Task DatabaseResetPreservesForegroundFailureCategoryWhenBackgroundRestoreIsRejected()
    {
        using var fixture = Create(backgroundEnabled: true);
        fixture.Platform.ForegroundEntryResult = new AndroidForegroundEntryResult(
            IsForegroundEntered: false,
            AndroidNotificationAvailability.ChannelDisabled,
            AndroidForegroundEntryFailureKind.ForegroundStartRejected,
            RequiresUserAction: true,
            "Foreground start rejected.");
        await using var host = fixture.Host;
        var client = await host.AttachInteractiveClientAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => client.ResetDatabaseAndRestartAsync());

        var state = await host.GetBackgroundStateFromAttachmentAsync(client);
        Assert.IsTrue(state.IsEnabled);
        Assert.IsFalse(state.IsOperational);
        Assert.AreEqual(AndroidBackgroundSyncFailureKind.ForegroundService, state.FailureKind);
        Assert.AreEqual(AndroidServiceStartPhase.ForegroundStartRejected, state.ServiceStartPhase);
        Assert.AreEqual(AndroidNotificationAvailability.ChannelDisabled, state.NotificationAvailability);
        Assert.IsTrue(state.RequiresUserAction);
        Assert.IsFalse(host.Snapshot.HasBackgroundLease);
        await client.DisposeAsync();
    }


    [TestMethod]
    public async Task ResetFailureDoesNotConstructReplacementRuntime()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        var client = await host.AttachInteractiveClientAsync();
        fixture.Runtime.ResetFailure = new IOException("reset failed");

        await Assert.ThrowsAsync<IOException>(
            () => client.ResetDatabaseAndRestartAsync());

        Assert.AreEqual(1, fixture.Factory.CreateCalls);
        Assert.AreEqual(1, fixture.Runtime.ResetCalls);
        Assert.AreEqual(BackendLifetimeReason.None, fixture.Coordinator.ActiveReasons);
        Assert.IsFalse(host.Snapshot.HasBackgroundLease);
        Assert.IsTrue(host.Snapshot.HasRuntimeComposition);
        await client.DisposeAsync();
    }


    [TestMethod]
    public async Task CancellationAfterResetCommitStillAdoptsTheCurrentActivityConnection()
    {
        using var fixture = Create(backgroundEnabled: false);
        await using var host = fixture.Host;
        await using var client = await host.AttachInteractiveClientAsync();
        using var cancellation = new CancellationTokenSource();
        fixture.Runtime.AfterReset = cancellation.Cancel;
        await client.ResetDatabaseAndRestartAsync(cancellation.Token);
        Assert.AreEqual(1, fixture.Runtime.ResetCalls);
        Assert.AreEqual(AndroidInteractiveAttachmentState.Active, client.AttachmentState);
        Assert.AreEqual(BackendLifetimeReason.InteractiveUi, fixture.Coordinator.ActiveReasons);
        Assert.IsInstanceOfType<AndroidAttachmentAuthorizedEndpoints>(await client.GetEndpointsAsync());
    }


    [TestMethod]
    public async Task EndpointAuthorityIsSuspendedWhileDatabaseResetOwnsTheTransition()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        var client = await host.AttachInteractiveClientAsync();
        var endpoints = await client.GetEndpointsAsync();
        var resetEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resetRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Runtime.ResetEntered = resetEntered;
        fixture.Runtime.ResetRelease = resetRelease.Task;

        var resetTask = client.ResetDatabaseAndRestartAsync();
        await resetEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        try
        {
            Assert.AreEqual(AndroidInteractiveAttachmentState.Resetting, client.AttachmentState);
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => endpoints.GetLocalDeviceInfoAsync());
        }
        finally
        {
            resetRelease.TrySetResult();
        }

        await resetTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.AreEqual(AndroidInteractiveAttachmentState.Active, client.AttachmentState);
        Assert.IsInstanceOfType<AndroidAttachmentAuthorizedEndpoints>(
            await client.GetEndpointsAsync());
        await client.DisposeAsync();
    }


    [TestMethod]
    public async Task ActivityReplacementWaitsForAdmittedDatabaseReset()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        var first = await host.AttachInteractiveClientAsync();
        var staleEndpoints = await first.GetEndpointsAsync();
        var resetEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resetRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Runtime.ResetEntered = resetEntered;
        fixture.Runtime.ResetRelease = resetRelease.Task;

        var resetTask = first.ResetDatabaseAndRestartAsync();
        await resetEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var replacementTask = host.AttachInteractiveClientAsync();
        Assert.IsFalse(replacementTask.IsCompleted);

        resetRelease.TrySetResult();
        await resetTask.WaitAsync(TimeSpan.FromSeconds(5));
        var second = await replacementTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.AreEqual(AndroidInteractiveAttachmentState.Disposed, first.AttachmentState);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => staleEndpoints.GetLocalDeviceInfoAsync());
        Assert.IsInstanceOfType<AndroidAttachmentAuthorizedEndpoints>(
            await second.GetEndpointsAsync());
        await second.DisposeAsync();
    }


    [TestMethod]
    public async Task BackgroundSettingChangeWaitsForAdmittedDatabaseReset()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        var client = await host.AttachInteractiveClientAsync();
        var resetEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resetRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Runtime.ResetEntered = resetEntered;
        fixture.Runtime.ResetRelease = resetRelease.Task;

        var resetTask = client.ResetDatabaseAndRestartAsync();
        await resetEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var disableTask = host.SetBackgroundEnabledFromAttachmentAsync(client, false);
        Assert.IsFalse(disableTask.IsCompleted);

        resetRelease.TrySetResult();
        await resetTask.WaitAsync(TimeSpan.FromSeconds(5));
        var state = await disableTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.IsFalse(state.IsEnabled);
        Assert.IsFalse(host.Snapshot.HasBackgroundLease);
        Assert.AreEqual(BackendLifetimeReason.InteractiveUi, fixture.Coordinator.ActiveReasons);
        await client.DisposeAsync();
    }


    [TestMethod]
    public async Task ServiceDisposalWaitsForAdmittedDatabaseResetAndDisposesOnce()
    {
        using var fixture = Create(backgroundEnabled: true);
        var host = fixture.Host;
        var client = await host.AttachInteractiveClientAsync();
        var resetEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resetRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Runtime.ResetEntered = resetEntered;
        fixture.Runtime.ResetRelease = resetRelease.Task;

        var resetTask = client.ResetDatabaseAndRestartAsync();
        await resetEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var disposeTask = host.DisposeAsync().AsTask();
        Assert.IsFalse(disposeTask.IsCompleted);

        resetRelease.TrySetResult();
        await resetTask.WaitAsync(TimeSpan.FromSeconds(5));
        await disposeTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.IsTrue(host.Snapshot.IsDisposed);
        Assert.AreEqual(AndroidInteractiveAttachmentState.Disposed, client.AttachmentState);
        Assert.AreEqual(1, fixture.Runtime.DisposeCalls);
    }


    [TestMethod]
    public async Task SafeResetFailureRestoresCurrentAttachmentAuthorityForReconnect()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        var client = await host.AttachInteractiveClientAsync();
        fixture.Runtime.ResetFailure = new IOException("reset failed");

        await Assert.ThrowsAsync<IOException>(
            () => client.ResetDatabaseAndRestartAsync());

        Assert.AreEqual(AndroidInteractiveAttachmentState.Active, client.AttachmentState);
        await client.ConnectAsync();
        Assert.IsInstanceOfType<AndroidAttachmentAuthorizedEndpoints>(
            await client.GetEndpointsAsync());
        await client.DisposeAsync();
    }


    [TestMethod]
    public async Task UnsafeCleanupDuringDatabaseResetDisposesAttachmentAndClosesAdmission()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        var client = await host.AttachInteractiveClientAsync();
        fixture.Runtime.InteractiveSessionDisposeFailure = new IOException("interactive cleanup failed");
        fixture.Runtime.StopFailure = new IOException("runtime recovery failed");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => client.ResetDatabaseAndRestartAsync());
        await client.DisposeAsync();

        Assert.AreEqual(AndroidInteractiveAttachmentState.Disposed, client.AttachmentState);
        Assert.IsTrue(host.Snapshot.IsRuntimeUnsafe);
        Assert.IsFalse(host.Snapshot.AcceptsInteractiveAttachments);
        Assert.AreEqual(1, fixture.Platform.RequestProcessTerminationCalls);
    }
}
