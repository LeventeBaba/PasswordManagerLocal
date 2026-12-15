using PasswordManagerLocal.Common.Contracts.Models.Runtime;
using PasswordManagerLocal.Common.Contracts.Abstractions.Runtime;

namespace PasswordManagerLocal.Common.Tests.Frontend.Information;

internal sealed class OfflineHelpRuntime : IBackendRuntimeClient
{
    public BackendRuntimeSnapshot Snapshot { get; } = new(BackendRuntimeState.Failed,
        BackendRuntimeFailureKind.StartupFailure, null, DateTimeOffset.UtcNow);

    public event EventHandler<BackendRuntimeStateChangedEventArgs>? StateChanged { add { } remove { } }

    public Task ConnectAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task WaitUntilReadyAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task ResetDatabaseAndRestartAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
