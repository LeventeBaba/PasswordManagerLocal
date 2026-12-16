using PasswordManagerLocal.Common.Core.Abstractions.Runtime;

namespace PasswordManagerLocal.Windows.Tests.Agent.Preferences;

internal sealed class PreferencesNotificationRuntime : IBackendRuntimeClient
{
    public BackendRuntimeSnapshot Snapshot { get; private set; } =
        new(BackendRuntimeState.Starting, BackendRuntimeFailureKind.None, null, DateTimeOffset.UtcNow);
    public event EventHandler<BackendRuntimeStateChangedEventArgs>? StateChanged;
    public void MarkReady()
    {
        var previous = Snapshot;
        Snapshot = new BackendRuntimeSnapshot(BackendRuntimeState.Ready, BackendRuntimeFailureKind.None, null, DateTimeOffset.UtcNow);
        StateChanged?.Invoke(this, new BackendRuntimeStateChangedEventArgs(previous, Snapshot));
    }


    public Task ConnectAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();


    public Task WaitUntilReadyAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();


    public Task ResetDatabaseAndRestartAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();


    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
