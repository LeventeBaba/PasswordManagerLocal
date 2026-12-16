using PasswordManagerLocal.Android.Runtime.BackgroundSync;
using PasswordManagerLocal.Android.Runtime.ForegroundService;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Models.Runtime;
using static PasswordManagerLocal.Common.Tests.AndroidRuntime.AndroidRuntimeServiceHostFixture;

namespace PasswordManagerLocal.Common.Tests.AndroidRuntime;

[TestClass]
public sealed class AndroidBackgroundRuntimeTests
{
    [TestMethod]
    public async Task DisabledRestorationStopsStartedServiceWithoutCreatingRuntime()
    {
        using var fixture = Create(backgroundEnabled: false);
        await using var host = fixture.Host;

        await host.RestoreBackgroundStateAsync();

        Assert.AreEqual(0, fixture.Factory.CreateCalls);
        Assert.AreEqual(BackendLifetimeReason.None, fixture.Coordinator.ActiveReasons);
        Assert.IsFalse(host.Snapshot.HasRuntimeComposition);
        Assert.IsFalse(host.Snapshot.HasBackgroundLease);
        Assert.IsFalse(fixture.Platform.IsForeground);
        Assert.AreEqual(1, fixture.Platform.RequestStopCalls);
    }


    [TestMethod]
    public async Task RestorationSettingReadFailureRemainsDegradedAndCreatesNoRuntime()
    {
        using var fixture = Create(backgroundEnabled: true);
        fixture.Settings.ReadFailure = new IOException("settings unavailable");
        await using var host = fixture.Host;

        var state = await host.RestoreBackgroundStateAsync();

        Assert.IsTrue(state.IsDegraded);
        Assert.AreEqual(AndroidBackgroundSyncFailureKind.SettingRead, state.FailureKind);
        Assert.AreEqual(AndroidServiceStartPhase.RuntimeStartupFailed, state.ServiceStartPhase);
        Assert.IsFalse(state.IsRuntimeReady);
        Assert.IsFalse(state.IsForegroundActive);
        Assert.AreEqual(0, fixture.Factory.CreateCalls);
        Assert.AreEqual(BackendLifetimeReason.None, fixture.Coordinator.ActiveReasons);
        Assert.AreEqual(1, fixture.Platform.RequestStopCalls);
    }


    [TestMethod]
    public async Task TransientRestorationSettingReadFailureCanRecoverOnLaterStart()
    {
        using var fixture = Create(backgroundEnabled: true);
        fixture.Settings.ReadFailure = new IOException("settings unavailable");
        await using var host = fixture.Host;

        var failed = await host.RestoreBackgroundStateAsync();
        fixture.Settings.ReadFailure = null;
        var recovered = await host.RestoreBackgroundStateAsync();

        Assert.AreEqual(AndroidBackgroundSyncFailureKind.SettingRead, failed.FailureKind);
        Assert.IsTrue(recovered.IsOperational);
        Assert.AreEqual(2, fixture.Settings.ReadCalls);
        Assert.AreEqual(1, fixture.Factory.CreateCalls);
        Assert.AreEqual(BackendLifetimeReason.BackgroundSync, fixture.Coordinator.ActiveReasons);
    }


    [TestMethod]
    public async Task EnabledRestorationStartsForegroundAndAcquiresOneBackgroundLease()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;

        await host.RestoreBackgroundStateAsync();

        Assert.AreEqual(1, fixture.Factory.CreateCalls);
        Assert.AreEqual(1, fixture.Platform.EnsureServiceStartedCalls);
        Assert.AreEqual(1, fixture.Platform.EnterForegroundCalls);
        Assert.AreEqual(BackendLifetimeReason.BackgroundSync, fixture.Coordinator.ActiveReasons);
        Assert.IsTrue(host.Snapshot.HasBackgroundLease);
        Assert.IsTrue(host.Snapshot.IsForeground);
        Assert.AreEqual(
            AndroidForegroundNotificationState.BackgroundSynchronizationActive,
            fixture.Platform.LastNotificationState);
    }


    [TestMethod]
    public async Task RestorationRuntimeStartupFailureReportsDegradedAndCleansPartialComposition()
    {
        using var fixture = Create(backgroundEnabled: true);
        fixture.Runtime.StartupFailure = new InvalidOperationException("runtime startup failed");
        await using var host = fixture.Host;

        await host.RestoreBackgroundStateAsync();
        var state = await host.GetBackgroundStateAsync();

        Assert.IsTrue(state.IsEnabled);
        Assert.IsTrue(state.IsDegraded);
        Assert.AreEqual(AndroidBackgroundSyncFailureKind.RuntimeLease, state.FailureKind);
        Assert.AreEqual(1, fixture.Factory.CreateCalls);
        Assert.AreEqual(1, fixture.Runtime.DisposeCalls);
        Assert.AreEqual(BackendLifetimeReason.None, fixture.Coordinator.ActiveReasons);
        Assert.IsFalse(host.Snapshot.HasRuntimeComposition);
        Assert.IsFalse(fixture.Platform.IsForeground);
        Assert.IsFalse(fixture.Platform.IsServiceStarted);
    }


    [TestMethod]
    public async Task RepeatedRestorationDoesNotDuplicateRuntimeOrBackgroundLease()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;

        await host.RestoreBackgroundStateAsync();
        await host.RestoreBackgroundStateAsync();

        Assert.AreEqual(1, fixture.Factory.CreateCalls);
        Assert.AreEqual(1, fixture.Runtime.EnsureStartedCalls);
        Assert.AreEqual(1, fixture.Platform.EnsureServiceStartedCalls);
        Assert.AreEqual(1, fixture.Platform.EnterForegroundCalls);
        Assert.AreEqual(BackendLifetimeReason.BackgroundSync, fixture.Coordinator.ActiveReasons);
    }


    [TestMethod]
    public async Task BackgroundDisableWithoutInteractiveStopsRuntimeForegroundAndService()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        await host.RestoreBackgroundStateAsync();

        var state = await host.SetBackgroundEnabledFromServiceAsync(false);

        Assert.IsFalse(state.IsEnabled);
        Assert.AreEqual(BackendLifetimeReason.None, fixture.Coordinator.ActiveReasons);
        Assert.AreEqual(1, fixture.Runtime.StopCalls);
        Assert.AreEqual(1, fixture.Runtime.DisposeCalls);
        Assert.IsFalse(fixture.Platform.IsForeground);
        Assert.IsFalse(fixture.Platform.IsServiceStarted);
        Assert.IsFalse(host.Snapshot.HasRuntimeComposition);
    }


    [TestMethod]
    public async Task EnableAndDisableWhileInteractiveRetainsInteractiveLease()
    {
        using var fixture = Create(backgroundEnabled: false);
        await using var host = fixture.Host;
        var client = await host.AttachInteractiveClientAsync();

        var enabled = await host.SetBackgroundEnabledFromServiceAsync(true);
        Assert.IsTrue(enabled.IsEnabled);
        Assert.AreEqual(
            BackendLifetimeReason.InteractiveUi | BackendLifetimeReason.BackgroundSync,
            fixture.Coordinator.ActiveReasons);

        var disabled = await host.SetBackgroundEnabledFromServiceAsync(false);
        Assert.IsFalse(disabled.IsEnabled);
        Assert.AreEqual(BackendLifetimeReason.InteractiveUi, fixture.Coordinator.ActiveReasons);
        Assert.IsTrue(host.Snapshot.HasRuntimeComposition);
        Assert.IsFalse(host.Snapshot.IsForeground);

        await client.DisposeAsync();
    }


    [TestMethod]
    public async Task SecureStorageUnavailableDefersBackgroundRuntimeUntilUnlock()
    {
        using var fixture = Create(backgroundEnabled: true, secureStorageAvailable: false);
        await using var host = fixture.Host;

        await host.RestoreBackgroundStateAsync();
        var deferred = await host.GetBackgroundStateAsync();

        Assert.IsTrue(deferred.IsEnabled);
        Assert.IsTrue(deferred.IsSecureStorageDeferred);
        Assert.AreEqual(AndroidServiceStartPhase.DeferredUntilUnlock, deferred.ServiceStartPhase);
        Assert.IsTrue(deferred.IsForegroundActive);
        Assert.AreEqual(0, fixture.Settings.ReadCalls);
        Assert.AreEqual(0, fixture.Factory.CreateCalls);
        Assert.AreEqual(BackendLifetimeReason.None, fixture.Coordinator.ActiveReasons);

        fixture.SecureStorage.IsAvailable = true;
        await host.RestoreBackgroundStateAsync();

        Assert.AreEqual(1, fixture.Factory.CreateCalls);
        Assert.AreEqual(BackendLifetimeReason.BackgroundSync, fixture.Coordinator.ActiveReasons);
    }


    [TestMethod]
    public async Task SettingMutationDoesNotReadOrWriteBeforeSecureStorageIsAvailable()
    {
        using var fixture = Create(backgroundEnabled: false, secureStorageAvailable: false);
        await using var host = fixture.Host;

        var state = await host.SetBackgroundEnabledFromServiceAsync(true);

        Assert.IsFalse(state.IsAvailable);
        Assert.IsTrue(state.IsDegraded);
        Assert.AreEqual(AndroidBackgroundSyncFailureKind.SecureStorageDeferred, state.FailureKind);
        Assert.AreEqual(AndroidServiceStartPhase.DeferredUntilUnlock, state.ServiceStartPhase);
        Assert.AreEqual(0, fixture.Settings.ReadCalls);
        Assert.AreEqual(0, fixture.Settings.WriteCalls);
        Assert.AreEqual(0, fixture.Factory.CreateCalls);
    }


    [TestMethod]
    public async Task DisabledNotificationsProduceTruthfulDegradedEnabledState()
    {
        using var fixture = Create(backgroundEnabled: false);
        fixture.Platform.AreNotificationsEnabled = false;
        await using var host = fixture.Host;

        var state = await host.SetBackgroundEnabledFromServiceAsync(true);

        Assert.IsTrue(state.IsEnabled);
        Assert.IsTrue(state.IsDegraded);
        Assert.AreEqual(AndroidBackgroundSyncFailureKind.ForegroundService, state.FailureKind);
        Assert.IsTrue(state.IsBackgroundLeaseActive);
        Assert.IsFalse(state.IsOperational);
        Assert.IsTrue(state.RequiresUserAction);
        Assert.AreEqual(
            AndroidNotificationAvailability.ApplicationDisabled,
            state.NotificationAvailability);
    }


    [TestMethod]
    public async Task ForegroundStartFailurePreservesEnabledSettingWithoutCreatingRuntime()
    {
        using var fixture = Create(backgroundEnabled: false);
        fixture.Platform.EnterForegroundFailure = new InvalidOperationException("foreground denied");
        await using var host = fixture.Host;

        var state = await host.SetBackgroundEnabledFromServiceAsync(true);

        Assert.IsTrue(state.IsEnabled);
        Assert.IsTrue(fixture.Settings.Current.IsEnabled);
        Assert.IsTrue(state.IsDegraded);
        Assert.AreEqual(AndroidBackgroundSyncFailureKind.RuntimeLease, state.FailureKind);
        Assert.AreEqual(1, fixture.Settings.WriteCalls);
        Assert.AreEqual(0, fixture.Factory.CreateCalls);
        Assert.AreEqual(BackendLifetimeReason.None, fixture.Coordinator.ActiveReasons);
        Assert.IsFalse(fixture.Platform.IsForeground);
    }


    [TestMethod]
    public async Task RuntimeStartupFailurePreservesEnabledSettingAndCleansPartialComposition()
    {
        using var fixture = Create(backgroundEnabled: false);
        fixture.Runtime.StartupFailure = new InvalidOperationException("runtime startup failed");
        await using var host = fixture.Host;

        var state = await host.SetBackgroundEnabledFromServiceAsync(true);

        Assert.IsTrue(state.IsEnabled);
        Assert.IsTrue(fixture.Settings.Current.IsEnabled);
        Assert.IsTrue(state.IsDegraded);
        Assert.AreEqual(AndroidBackgroundSyncFailureKind.RuntimeLease, state.FailureKind);
        Assert.AreEqual(1, fixture.Settings.WriteCalls);
        Assert.AreEqual(1, fixture.Factory.CreateCalls);
        Assert.AreEqual(1, fixture.Runtime.DisposeCalls);
        Assert.AreEqual(BackendLifetimeReason.None, fixture.Coordinator.ActiveReasons);
        Assert.IsFalse(host.Snapshot.HasRuntimeComposition);
        Assert.IsFalse(fixture.Platform.IsForeground);
    }


    [TestMethod]
    public async Task SettingPersistenceFailureReportsTruthfulPreviousState()
    {
        using var fixture = Create(backgroundEnabled: false);
        fixture.Settings.WriteFailure = new IOException("settings unavailable");
        await using var host = fixture.Host;

        var state = await host.SetBackgroundEnabledFromServiceAsync(true);

        Assert.IsFalse(state.IsEnabled);
        Assert.AreEqual(AndroidBackgroundSyncFailureKind.SettingPersistence, state.FailureKind);
        Assert.AreEqual(0, fixture.Factory.CreateCalls);
    }


    [TestMethod]
    public async Task EnableWriteExceptionWithAuthoritativeEnabledReadbackStillStartsBackgroundRuntime()
    {
        using var fixture = Create(backgroundEnabled: false);
        fixture.Settings.WriteFailure = new IOException("write reported failure after commit");
        fixture.Settings.CommitBeforeWriteFailure = true;
        await using var host = fixture.Host;

        var state = await host.SetBackgroundEnabledFromServiceAsync(true);

        Assert.IsTrue(state.IsEnabled);
        Assert.IsFalse(state.IsDegraded);
        Assert.AreEqual(AndroidBackgroundSyncFailureKind.None, state.FailureKind);
        Assert.AreEqual(BackendLifetimeReason.BackgroundSync, fixture.Coordinator.ActiveReasons);
    }


    [TestMethod]
    public async Task DisableWriteExceptionWithAuthoritativeDisabledReadbackStillStopsBackgroundRuntime()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        await host.RestoreBackgroundStateAsync();
        fixture.Settings.WriteFailure = new IOException("write reported failure after commit");
        fixture.Settings.CommitBeforeWriteFailure = true;

        var state = await host.SetBackgroundEnabledFromServiceAsync(false);

        Assert.IsFalse(state.IsEnabled);
        Assert.IsFalse(state.IsDegraded);
        Assert.AreEqual(AndroidBackgroundSyncFailureKind.None, state.FailureKind);
        Assert.AreEqual(BackendLifetimeReason.None, fixture.Coordinator.ActiveReasons);
        Assert.IsFalse(host.Snapshot.HasRuntimeComposition);
    }


    [TestMethod]
    public async Task SettingWriteAndReadbackFailureReportsUncertainOutcome()
    {
        using var fixture = Create(backgroundEnabled: false);
        await using var host = fixture.Host;
        await host.GetBackgroundStateAsync();
        fixture.Settings.WriteFailure = new IOException("settings write failed");
        fixture.Settings.ReadFailure = new IOException("settings readback failed");

        var state = await host.SetBackgroundEnabledFromServiceAsync(true);

        Assert.IsTrue(state.IsDegraded);
        Assert.AreEqual(AndroidBackgroundSyncFailureKind.Rollback, state.FailureKind);
        Assert.AreEqual(BackendLifetimeReason.None, fixture.Coordinator.ActiveReasons);
        Assert.AreEqual(0, fixture.Factory.CreateCalls);
    }


    [TestMethod]
    public async Task ServiceRestorationNeedsNoActivityAuthority()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;

        await host.RestoreBackgroundStateAsync();

        Assert.IsFalse(host.Snapshot.HasInteractiveAttachment);
        Assert.IsTrue(host.Snapshot.HasBackgroundLease);
        Assert.IsTrue(host.Snapshot.AcceptsInteractiveAttachments);
    }


    [TestMethod]
    public async Task ForegroundEntryRejectionResultPreservesDesiredSettingWithoutCreatingRuntime()
    {
        using var fixture = Create(backgroundEnabled: false);
        fixture.Platform.ForegroundEntryResult = new AndroidForegroundEntryResult(
            IsForegroundEntered: false,
            AndroidNotificationAvailability.ChannelDisabled,
            AndroidForegroundEntryFailureKind.ForegroundStartRejected,
            RequiresUserAction: true,
            "Foreground start rejected.");
        await using var host = fixture.Host;

        var state = await host.SetBackgroundEnabledFromServiceAsync(true);

        Assert.IsTrue(state.IsEnabled);
        Assert.IsTrue(fixture.Settings.Current.IsEnabled);
        Assert.IsFalse(state.IsOperational);
        Assert.IsTrue(state.RequiresUserAction);
        Assert.AreEqual(AndroidBackgroundSyncFailureKind.ForegroundService, state.FailureKind);
        Assert.AreEqual(AndroidServiceStartPhase.ForegroundStartRejected, state.ServiceStartPhase);
        Assert.AreEqual(AndroidNotificationAvailability.ChannelDisabled, state.NotificationAvailability);
        Assert.AreEqual(0, fixture.Factory.CreateCalls);
        Assert.AreEqual(BackendLifetimeReason.None, fixture.Coordinator.ActiveReasons);
    }


    [TestMethod]
    public async Task EnabledBackgroundPreference_WithNoSyncWork_ReleasesForegroundAndLease()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        fixture.Runtime.SetSyncSnapshot(new SyncRuntimeSnapshot(SyncRuntimeState.Disabled, null));
        var state = await host.RestoreBackgroundStateAsync();
        Assert.IsTrue(fixture.Settings.Current.IsEnabled);
        Assert.IsTrue(state.IsEnabled);
        Assert.IsFalse(host.Snapshot.HasBackgroundLease);
        Assert.IsFalse(host.Snapshot.IsForeground);
        Assert.AreEqual(BackendLifetimeReason.None, fixture.Coordinator.ActiveReasons);
    }


    [TestMethod]
    public async Task DeliveryCompletionReleasesForeground_AndNewWorkReacquiresItWithoutChangingPreference()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        await host.RestoreBackgroundStateAsync();
        await using var client = await host.AttachInteractiveClientAsync();
        fixture.Runtime.SetSyncSnapshot(new SyncRuntimeSnapshot(SyncRuntimeState.Disabled, null));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (host.Snapshot.HasBackgroundLease) await Task.Delay(10, deadline.Token);
        Assert.IsFalse(host.Snapshot.IsForeground);
        Assert.IsTrue(host.Snapshot.HasInteractiveAttachment);
        Assert.IsTrue(fixture.Settings.Current.IsEnabled);
        fixture.Runtime.SetSyncSnapshot(new SyncRuntimeSnapshot(SyncRuntimeState.Running, null));
        while (!host.Snapshot.HasBackgroundLease) await Task.Delay(10, deadline.Token);
        Assert.IsTrue(host.Snapshot.IsForeground);
        Assert.IsTrue(fixture.Settings.Current.IsEnabled);
        Assert.AreEqual(BackendLifetimeReason.InteractiveUi | BackendLifetimeReason.BackgroundSync, fixture.Coordinator.ActiveReasons);
    }


    [TestMethod]
    public async Task EnabledIdleIsHealthyAndKeepsPreferenceWithoutForegroundService()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        fixture.Runtime.SetSyncSnapshot(new SyncRuntimeSnapshot(SyncRuntimeState.Disabled, null));
        var state = await host.RestoreBackgroundStateAsync();
        Assert.AreEqual(BackgroundSyncOperationalState.EnabledIdle, state.OperationalState);
        Assert.IsFalse(state.IsDegraded);
        Assert.IsTrue(state.IsOperational);
        Assert.IsFalse(state.IsForegroundActive);
        Assert.IsTrue(fixture.Settings.Current.IsEnabled);
    }


    [TestMethod]
    public async Task RecoverableSyncFailureKeepsForegroundOwnership_AndReportsRetryingAfterActivityCloses()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        await host.RestoreBackgroundStateAsync();
        var client = await host.AttachInteractiveClientAsync();
        fixture.Runtime.SetSyncSnapshot(new SyncRuntimeSnapshot(SyncRuntimeState.Degraded, new IOException("transient discovery failure")));
        var state = await host.GetBackgroundStateFromAttachmentAsync(client);
        Assert.AreEqual(BackgroundSyncOperationalState.DegradedRetrying, state.OperationalState);
        Assert.IsTrue(state.IsDegraded);
        Assert.IsFalse(state.IsOperational);
        Assert.IsFalse(state.IsRuntimeReady);
        Assert.IsTrue(state.IsForegroundActive);
        await client.DisposeAsync();
        Assert.IsTrue(host.Snapshot.HasBackgroundLease);
        Assert.IsFalse(host.Snapshot.HasInteractiveAttachment);
        fixture.Runtime.SetSyncSnapshot(new SyncRuntimeSnapshot(SyncRuntimeState.Running, null));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!(await host.GetBackgroundStateAsync()).IsOperational) await Task.Delay(5, timeout.Token);
    }


    [TestMethod]
    public async Task UnsafeSyncFailureReportsRestartRequiredWithoutStartingAnotherOwner()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        await host.RestoreBackgroundStateAsync();
        await using var client = await host.AttachInteractiveClientAsync();
        fixture.Runtime.SetSyncSnapshot(new SyncRuntimeSnapshot(SyncRuntimeState.Degraded,
            new IOException("uncertain socket ownership"), RequiresProcessRestart: true));
        var state = await host.GetBackgroundStateFromAttachmentAsync(client);
        Assert.AreEqual(BackgroundSyncOperationalState.RestartRequired, state.OperationalState);
        Assert.IsTrue(state.RequiresProcessRestart);
        Assert.IsTrue(state.RequiresUserAction);
        Assert.IsFalse(state.IsOperational);
        Assert.IsTrue(host.Snapshot.IsRuntimeUnsafe);
        Assert.AreEqual(1, fixture.Factory.CreateCalls);
    }


    [TestMethod]
    public async Task DuplicateRecoveryAndFinalReceiptEvents_WithActivityReplacement_PreserveSingleForegroundOwner()
    {
        using var fixture = Create(backgroundEnabled: true);
        await using var host = fixture.Host;
        await host.RestoreBackgroundStateAsync();
        for (var index = 0; index < 8; index++)
        {
            var client = await host.AttachInteractiveClientAsync();
            try
            {
                fixture.Runtime.SetSyncSnapshot(new(SyncRuntimeState.Degraded, new IOException("transient listener failure"),
                    SyncRuntimeReason.NormalProfileSynchronization | SyncRuntimeReason.PendingRevocationDelivery));
                var degraded = await host.GetBackgroundStateFromAttachmentAsync(client);
                Assert.AreEqual(BackgroundSyncOperationalState.DegradedRetrying, degraded.OperationalState);
                Assert.IsTrue(degraded.IsForegroundActive);
                Assert.IsFalse(degraded.IsRuntimeReady);
                fixture.Runtime.SetSyncSnapshot(new(SyncRuntimeState.Running, null, SyncRuntimeReason.NormalProfileSynchronization));
                var recovered = await host.GetBackgroundStateFromAttachmentAsync(client);
                Assert.AreEqual(BackgroundSyncOperationalState.Running, recovered.OperationalState);
            }
            finally { await client.DisposeAsync(); }
            Assert.IsTrue(host.Snapshot.HasBackgroundLease);
            Assert.IsFalse(host.Snapshot.HasInteractiveAttachment);
            Assert.IsTrue(fixture.Platform.IsForeground);
            Assert.AreEqual(BackendLifetimeReason.BackgroundSync, fixture.Coordinator.ActiveReasons);
            Assert.AreEqual(1, fixture.Factory.CreateCalls);
            Assert.AreEqual(0, fixture.Runtime.DisposeCalls);
            Assert.AreEqual(0, fixture.Runtime.StopCalls);
        }
        Assert.IsTrue(fixture.Settings.Current.IsEnabled);
        Assert.AreEqual(0, fixture.Platform.RequestProcessTerminationCalls);
    }
}
