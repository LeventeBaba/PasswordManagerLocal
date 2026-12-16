using PasswordManagerLocal.Common.Backend.Abstractions.Hosting;
using PasswordManagerLocal.Common.Backend.Abstractions.Notifications;
using PasswordManagerLocal.Windows.Agent.Backend;

namespace PasswordManagerLocal.Windows.Agent.Abstractions;

public interface IWindowsAgentBackendRuntimeOwner : IAsyncDisposable
{
    WindowsAgentBackendOwnerSnapshot Snapshot { get; }
    IBackendChangeSource? ChangeSource { get; }
    event EventHandler? StateChanged;

    Task StartAsync(CancellationToken cancellationToken = default);


    Task<IBackendRuntimeLease> AcquireBackgroundSyncLeaseAsync(
        CancellationToken cancellationToken = default);


    Task<AgentInteractiveBackendBinding> OpenInteractiveBindingAsync(
        CancellationToken cancellationToken = default);


    Task ResetDatabaseAsync(CancellationToken cancellationToken = default);


    Task StopAsync(CancellationToken cancellationToken = default);


    void RequireProcessRestart(Exception failure);
}
