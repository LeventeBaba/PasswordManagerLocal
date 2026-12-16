using System.Runtime.CompilerServices;
using System.Threading.Channels;
using System.Collections.Concurrent;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Abstractions.Runtime;
using PasswordManagerLocal.Common.Frontend.Services.Refresh;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;

namespace PasswordManagerLocal.Common.Tests.Frontend;

internal sealed class FakeFrontendRuntimeClient : IBackendRuntimeClient
{
    private BackendRuntimeSnapshot _snapshot = CreateSnapshot(BackendRuntimeState.NotStarted);

    public BackendRuntimeSnapshot Snapshot => _snapshot;
    public event EventHandler<BackendRuntimeStateChangedEventArgs>? StateChanged;

    public Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        SetReady(true);
        return Task.CompletedTask;
    }


    public Task WaitUntilReadyAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        SetReady(true);
        return Task.CompletedTask;
    }


    public Task ResetDatabaseAndRestartAsync(CancellationToken cancellationToken = default) =>
        ConnectAsync(cancellationToken);


    public ValueTask DisposeAsync() => ValueTask.CompletedTask;


    public void SetReady(bool ready)
    {
        var previous = _snapshot;
        _snapshot = CreateSnapshot(ready ? BackendRuntimeState.Ready : BackendRuntimeState.Stopped);
        StateChanged?.Invoke(this, new BackendRuntimeStateChangedEventArgs(previous, _snapshot));
    }


    private static BackendRuntimeSnapshot CreateSnapshot(BackendRuntimeState state) => new(
        state,
        BackendRuntimeFailureKind.None,
        null,
        DateTimeOffset.UnixEpoch);
}
