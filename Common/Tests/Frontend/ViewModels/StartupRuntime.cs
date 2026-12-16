using System.Reflection;
using System.Windows.Input;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Abstractions.Runtime;
using PasswordManagerLocal.Common.Frontend.Services.Refresh;
using PasswordManagerLocal.Common.Frontend.ViewModels.Shell;
using PasswordManagerLocal.Common.Frontend.ViewModels;

namespace PasswordManagerLocal.Common.Tests.Frontend.ViewModels;

internal sealed class StartupRuntime : IBackendRuntimeClient
{
    public int ConnectCalls { get; private set; }
    public int ReadinessWaitCalls { get; private set; }
    public bool MarkReadyOnConnect { get; init; } = true;
    public bool CompleteReadinessWithoutReadySnapshot { get; init; }
    public BackendRuntimeSnapshot Snapshot { get; private set; } =
        new(BackendRuntimeState.Ready, BackendRuntimeFailureKind.None, null, DateTimeOffset.UtcNow);
    public event EventHandler<BackendRuntimeStateChangedEventArgs>? StateChanged;
    public Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ConnectCalls++;
        if (MarkReadyOnConnect)
            SetState(BackendRuntimeState.Ready, publish: false);
        return Task.CompletedTask;
    }


    public Task WaitUntilReadyAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ReadinessWaitCalls++;
        return Snapshot.IsReady || CompleteReadinessWithoutReadySnapshot
            ? Task.CompletedTask : Task.FromException(new IOException());
    }


    public void SetState(BackendRuntimeState state, bool publish)
    {
        var previous = Snapshot;
        Snapshot = new BackendRuntimeSnapshot(state, BackendRuntimeFailureKind.None, null, DateTimeOffset.UtcNow);
        if (publish)
            StateChanged?.Invoke(this, new BackendRuntimeStateChangedEventArgs(previous, Snapshot));
    }


    public Task ResetDatabaseAndRestartAsync(CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();


    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
