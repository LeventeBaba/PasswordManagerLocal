using System.Diagnostics;

namespace PasswordManagerLocal.Windows.Frontend.Abstractions.AgentConnection;

public interface IWindowsAgentProcessLauncher
{
    bool TryStart(ProcessStartInfo startInfo);
}
