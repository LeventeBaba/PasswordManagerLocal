using PasswordManagerLocal.Windows.IPC.Contracts;

namespace PasswordManagerLocal.Windows.Agent.Abstractions;

public interface IWindowsAgentDatabaseResetCoordinator
{
    bool IsResetting { get; }
    Task<DatabaseResetResultDto> ResetAsync(CancellationToken cancellationToken = default);
}
