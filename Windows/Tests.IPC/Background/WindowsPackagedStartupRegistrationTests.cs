using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Contracts.Models.BackgroundSync;
using PasswordManagerLocal.Windows.Agent.Background;
using PasswordManagerLocal.Windows.Agent.Hosting;
using PasswordManagerLocal.Windows.Agent.Lifecycle;
using PasswordManagerLocal.Windows.Ipc.Contracts;
using PasswordManagerLocal.Windows.Tests.IPC.Infrastructure;

namespace PasswordManagerLocal.Windows.Tests.IPC.Background;

[TestClass]
public sealed class WindowsPackagedStartupRegistrationTests
{
    [TestMethod]
    [DataRow(WindowsStartupTaskState.Disabled)]
    [DataRow(WindowsStartupTaskState.DisabledByUser)]
    [DataRow(WindowsStartupTaskState.DisabledByPolicy)]
    public async Task StartupNeverEnablesADisabledTask(WindowsStartupTaskState initial)
    {
        var task = new FakeWindowsStartupTask { State = initial };
        var registration = new WindowsPackagedStartupRegistration(task);

        await Assert.ThrowsExactlyAsync<WindowsStartupTaskUnavailableException>(() => registration.RestoreAtStartupAsync());

        Assert.AreEqual(initial, task.State);
        Assert.AreEqual(0, task.EnableCount);
        var snapshot = await registration.ReadAsync();
        Assert.IsTrue(snapshot.EntryExists);
        Assert.IsFalse(snapshot.HasActiveRegistration);
        Assert.IsFalse(snapshot.HasRegistrationMismatch);
    }

    [TestMethod]
    [DataRow(WindowsStartupTaskState.DisabledByUser)]
    [DataRow(WindowsStartupTaskState.DisabledByPolicy)]
    public async Task InteractiveRetryDoesNotAttemptToOverrideWindows(WindowsStartupTaskState initial)
    {
        var task = new FakeWindowsStartupTask { State = initial };
        var registration = new WindowsPackagedStartupRegistration(task);

        await Assert.ThrowsExactlyAsync<WindowsStartupTaskUnavailableException>(() => registration.RegisterAsync());

        Assert.AreEqual(initial, task.State);
        Assert.AreEqual(0, task.EnableCount);
    }

    [TestMethod]
    public async Task ExplicitEnableAndDisableKeepTheManifestDeclaration()
    {
        var task = new FakeWindowsStartupTask();
        var registration = new WindowsPackagedStartupRegistration(task);
        await registration.RegisterAsync();
        var enabled = await registration.ReadAsync();
        Assert.IsTrue(enabled.IsRegistered);
        Assert.AreEqual(1, task.EnableCount);

        await registration.UnregisterAsync();
        var disabled = await registration.ReadAsync();
        Assert.IsTrue(disabled.EntryExists);
        Assert.IsFalse(disabled.HasActiveRegistration);
        Assert.IsFalse(disabled.HasRegistrationMismatch);
        Assert.AreEqual(1, task.DisableCount);
    }

    [TestMethod]
    public async Task RollbackDoesNotUndoAUserDisableThatHappenedAfterTheSnapshot()
    {
        var task = new FakeWindowsStartupTask { State = WindowsStartupTaskState.Enabled };
        var registration = new WindowsPackagedStartupRegistration(task);
        var before = await registration.ReadAsync();
        task.State = WindowsStartupTaskState.DisabledByUser;

        await registration.RestoreAsync(before);

        Assert.AreEqual(WindowsStartupTaskState.DisabledByUser, task.State);
        Assert.AreEqual(0, task.EnableCount);
    }

    [TestMethod]
    public async Task PolicyEnabledTaskCannotBeReportedAsSuccessfullyDisabled()
    {
        var task = new FakeWindowsStartupTask { State = WindowsStartupTaskState.EnabledByPolicy };
        var registration = new WindowsPackagedStartupRegistration(task);
        await Assert.ThrowsExactlyAsync<WindowsStartupTaskUnavailableException>(() => registration.UnregisterAsync());
        Assert.IsTrue((await registration.ReadAsync()).IsRegistered);
        Assert.AreEqual(0, task.DisableCount);
    }

    [TestMethod]
    public async Task CoordinatorRecognizesADeclaredButDisabledTaskWithoutStartingTheBackend()
    {
        var task = new FakeWindowsStartupTask();
        var store = new FakeBackgroundSyncSettingsStore();
        var owner = new FakeWindowsAgentBackendRuntimeOwner();
        using var transitions = new WindowsAgentLifecycleTransitionCoordinator();
        var coordinator = new WindowsBackgroundSyncCoordinator(store, new WindowsPackagedStartupRegistration(task), owner,
            new WindowsAgentStateStore(), new WindowsAgentAdmissionGate(), transitions, AgentLocalizationTestFactory.CreateEnglish());

        await coordinator.InitializeAsync();
        var result = await coordinator.GetStateAsync();

        Assert.AreEqual(WindowsBackgroundSyncConsistency.Disabled, result.Consistency);
        Assert.AreEqual(0, owner.BackgroundLeaseAcquireCount);
        Assert.AreEqual(0, task.EnableCount);
    }

    [TestMethod]
    public async Task CoordinatorKeepsSavedPreferenceButReportsWindowsUserDisableWithoutRepairLoop()
    {
        var task = new FakeWindowsStartupTask { State = WindowsStartupTaskState.DisabledByUser };
        var store = new FakeBackgroundSyncSettingsStore { Settings = new BackgroundSyncSettings(true) };
        var owner = new FakeWindowsAgentBackendRuntimeOwner();
        using var transitions = new WindowsAgentLifecycleTransitionCoordinator();
        var coordinator = new WindowsBackgroundSyncCoordinator(store, new WindowsPackagedStartupRegistration(task), owner,
            new WindowsAgentStateStore(), new WindowsAgentAdmissionGate(), transitions, AgentLocalizationTestFactory.CreateEnglish());

        await coordinator.InitializeAsync();
        var result = await coordinator.GetStateAsync();

        Assert.IsTrue(result.IsEnabled);
        Assert.IsFalse(result.IsStartupRegistered);
        Assert.IsFalse(result.IsBackgroundLeaseActive);
        Assert.AreEqual(WindowsBackgroundSyncFailureKind.StartupRegistration, result.FailureKind);
        Assert.AreEqual(0, task.EnableCount);
        Assert.AreEqual(0, store.WriteCount);
        Assert.AreEqual(0, owner.BackgroundLeaseAcquireCount);
        StringAssert.Contains(result.Failure!.SafeMessage, "Windows Settings");
    }
}
