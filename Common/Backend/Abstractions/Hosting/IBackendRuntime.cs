using PasswordManagerLocal.Common.Contracts.Models.Runtime;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Abstractions.Notifications;
using PasswordManagerLocal.Common.Backend.Models.Runtime;

namespace PasswordManagerLocal.Common.Backend.Abstractions.Hosting;

public interface IBackendRuntime : IAsyncDisposable
{
    /// <summary>The event source for the active runtime, or null while no host is active.</summary>
    IBackendChangeSource? ChangeSource { get; }

    BackendRuntimeSnapshot Snapshot { get; }
    InteractiveSessionLifecycleSnapshot InteractiveSessionSnapshot { get; }
    SyncRuntimeSnapshot SyncSnapshot { get; }

    event EventHandler<BackendRuntimeStateChangedEventArgs>? StateChanged;
    event EventHandler<SyncRuntimeStateChangedEventArgs>? SyncStateChanged;

    Task EnsureStartedAsync(CancellationToken cancellationToken = default);


    Task WaitUntilReadyAsync(CancellationToken cancellationToken = default);


    Task<IInteractiveBackendSession> OpenInteractiveSessionAsync(
        CancellationToken cancellationToken = default);


    /// <summary>
    /// Explicitly resets eligible failed-startup storage. Cancellation may abort
    /// before destructive work; after that boundary the caller observes the outcome.
    /// </summary>
    Task ResetDatabaseAndRestartAsync(CancellationToken cancellationToken = default);


    Task StopAsync(CancellationToken cancellationToken = default);
}
