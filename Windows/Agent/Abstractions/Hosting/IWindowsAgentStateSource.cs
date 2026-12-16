using PasswordManagerLocal.Windows.IPC.Contracts;

namespace PasswordManagerLocal.Windows.Agent.Abstractions.Hosting;

public interface IWindowsAgentStateSource
{
    AgentState State { get; }
    DateTimeOffset? StartedAtUtc { get; }
    IpcFailureDto? LastFailure { get; }
}
