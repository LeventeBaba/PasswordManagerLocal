using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Windows.Agent.Backend;
using PasswordManagerLocal.Windows.Agent.Endpoint;
using PasswordManagerLocal.Windows.Agent.Hosting;
using PasswordManagerLocal.Common.Contracts.Models.Runtime;
using PasswordManagerLocal.Common.Contracts.Models.BackgroundSync;
using PasswordManagerLocal.Windows.Ipc.Contracts;
using PasswordManagerLocal.Windows.Tests.IPC.Infrastructure;

namespace PasswordManagerLocal.Windows.Tests.IPC.Agent;

[TestClass]
public sealed class WindowsAgentEndpointAdmissionPolicyTests
{
    [TestMethod]
    [DataRow(BackendRuntimeState.NotStarted)]
    [DataRow(BackendRuntimeState.Stopped)]
    public void RestartableRuntimeStatesAdmitEndpointRequests(BackendRuntimeState runtimeState)
    {
        var context = CreateContext();
        context.Owner.Snapshot = FakeWindowsAgentBackendRuntimeOwner.CreateSnapshot(
            ownerState: WindowsAgentBackendOwnerState.Ready, runtimeState: runtimeState);

        Assert.IsTrue(context.Policy.CanAcceptConnection);
        Assert.IsTrue(context.Policy.TryEnterRequest(out var lease));
        lease!.Dispose();
    }

    [TestMethod]
    public void FailedStoppingRestartRequiredAndClosedAdmissionRejectEndpointConnection()
    {
        var failed = CreateContext();
        failed.State.MarkFailed("fatal failure");
        Assert.IsFalse(failed.Policy.CanAcceptConnection);

        var stopping = CreateContext();
        stopping.State.MarkStopping();
        Assert.IsFalse(stopping.Policy.CanAcceptConnection);

        var restart = CreateContext();
        restart.Owner.RequireProcessRestart(new IOException("cleanup failed"));
        Assert.IsFalse(restart.Policy.CanAcceptConnection);

        var closed = CreateContext();
        closed.Gate.ClosePermanently();
        Assert.IsFalse(closed.Policy.CanAcceptConnection);
        Assert.IsFalse(closed.Policy.TryEnterRequest(out _));

        var runtimeFailed = CreateContext();
        runtimeFailed.Owner.Snapshot = FakeWindowsAgentBackendRuntimeOwner.CreateSnapshot(
            ownerState: WindowsAgentBackendOwnerState.Ready,
            runtimeState: BackendRuntimeState.Failed,
            runtimeFailureKind: BackendRuntimeFailureKind.DatabaseCompatibility);
        Assert.IsFalse(runtimeFailed.Policy.CanAcceptConnection);
    }

    [TestMethod]
    [DataRow(BackendRuntimeFailureKind.StorageUnavailable)]
    [DataRow(BackendRuntimeFailureKind.DatabaseUnreadable)]
    [DataRow(BackendRuntimeFailureKind.DatabaseResetIncomplete)]
    public void RetryableStartupFailureAdmitsOnlyTheConnectionHandshake(BackendRuntimeFailureKind failure)
    {
        var context = CreateContext();
        context.Owner.Snapshot = FakeWindowsAgentBackendRuntimeOwner.CreateSnapshot(
            ownerState: WindowsAgentBackendOwnerState.Failed, runtimeState: BackendRuntimeState.Failed,
            runtimeFailureKind: failure);
        Assert.IsTrue(context.Policy.CanAcceptConnection);
        Assert.IsFalse(context.Policy.TryEnterRequest(out var request));
        Assert.IsNull(request, "A handshake retry cannot grant access to endpoints before startup succeeds.");
        context.Owner.RequireProcessRestart(new IOException("unsafe shutdown"));
        Assert.IsFalse(context.Policy.CanAcceptConnection);
    }

    private static (
        WindowsAgentStateStore State,
        WindowsAgentAdmissionGate Gate,
        FakeWindowsAgentBackendRuntimeOwner Owner,
        WindowsAgentEndpointAdmissionPolicy Policy) CreateContext()
    {
        var state = new WindowsAgentStateStore();
        state.MarkRunning(DateTimeOffset.UtcNow);
        var gate = new WindowsAgentAdmissionGate();
        gate.Open();
        var owner = new FakeWindowsAgentBackendRuntimeOwner();
        var policy = new WindowsAgentEndpointAdmissionPolicy(
            gate,
            state,
            owner,
            () => WindowsAgentEndpointHostState.Ready);
        return (state, gate, owner, policy);
    }
}
