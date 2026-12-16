using PasswordManagerLocal.Windows.IPC.Contracts;

namespace PasswordManagerLocal.Windows.IPC.Abstractions.Server;

public interface IAgentExitRequestSink
{
    Task<bool> RequestExitAsync(
        AgentExitRequestDto request,
        CancellationToken cancellationToken);
}
