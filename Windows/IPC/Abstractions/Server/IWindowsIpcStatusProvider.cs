using PasswordManagerLocal.Windows.IPC.Contracts;

namespace PasswordManagerLocal.Windows.IPC.Abstractions.Server;

public interface IWindowsIpcStatusProvider
{
    Task<AgentStatusDto> GetAgentStatusAsync(CancellationToken cancellationToken);


    Task<BackendRuntimeStatusDto> GetBackendRuntimeStatusAsync(CancellationToken cancellationToken);


    Task<InteractiveSessionStatusDto> GetInteractiveSessionStatusAsync(CancellationToken cancellationToken);


    Task<SynchronizationStatusDto> GetSynchronizationStatusAsync(CancellationToken cancellationToken);
}
