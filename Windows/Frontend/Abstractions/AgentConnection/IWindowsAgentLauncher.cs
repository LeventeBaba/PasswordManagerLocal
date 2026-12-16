namespace PasswordManagerLocal.Windows.Frontend.Abstractions.AgentConnection;

public interface IWindowsAgentLauncher
{
    Task<bool> LaunchAsync(CancellationToken cancellationToken = default);
}
