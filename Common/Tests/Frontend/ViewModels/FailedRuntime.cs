using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Abstractions.Runtime;
using PasswordManagerLocal.Common.Frontend.Localization;
using PasswordManagerLocal.Common.Frontend.ViewModels;
using ReactiveUI;
using ReactiveUI.Primitives;
using PasswordManagerLocal.Common.Frontend.ViewModels.Shell;

namespace PasswordManagerLocal.Common.Tests.Frontend.ViewModels;

internal sealed class FailedRuntime : IBackendRuntimeClient
{
    private Exception _failure;
    public FailedRuntime(Exception failure, BackendRuntimeFailureKind kind)
    {
        _failure = failure;
        Snapshot = new BackendRuntimeSnapshot(
            kind == BackendRuntimeFailureKind.PlatformKeyUnavailable
                ? BackendRuntimeState.WaitingForDeviceUnlock : BackendRuntimeState.Failed,
            kind, failure, DateTimeOffset.UtcNow);
    }

    public BackendRuntimeSnapshot Snapshot { get; private set; }
    public int ResetCalls { get; private set; }
    public int ConnectCalls { get; private set; }
    public bool RecoverOnConnect { get; set; }
    public Task? ResetRelease { get; init; }
    public Exception? ResetFailure { get; init; }
    public event EventHandler<BackendRuntimeStateChangedEventArgs>? StateChanged { add { } remove { } }
    public Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        ConnectCalls++;
        if (!RecoverOnConnect) return Task.FromException(_failure);
        Snapshot = new BackendRuntimeSnapshot(BackendRuntimeState.Ready, BackendRuntimeFailureKind.None, null, DateTimeOffset.UtcNow);
        return Task.CompletedTask;
    }


    public Task WaitUntilReadyAsync(CancellationToken cancellationToken = default) =>
        Snapshot.IsReady ? Task.CompletedTask : Task.FromException(_failure);


    public void SetFailure(Exception failure, BackendRuntimeFailureKind kind)
    {
        _failure = failure;
        Snapshot = new BackendRuntimeSnapshot(BackendRuntimeState.WaitingForDeviceUnlock, kind, failure, DateTimeOffset.UtcNow);
    }


    public async Task ResetDatabaseAndRestartAsync(CancellationToken cancellationToken = default)
    {
        ResetCalls++;
        if (ResetRelease is not null) await ResetRelease;
        if (ResetFailure is not null) throw ResetFailure;
        Snapshot = new BackendRuntimeSnapshot(BackendRuntimeState.NotStarted,
            BackendRuntimeFailureKind.None, null, DateTimeOffset.UtcNow);
    }


    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
