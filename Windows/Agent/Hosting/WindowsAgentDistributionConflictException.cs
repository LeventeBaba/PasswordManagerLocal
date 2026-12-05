namespace PasswordManagerLocal.Windows.Agent.Hosting;

public sealed class WindowsAgentDistributionConflictException()
    : InvalidOperationException("Another Password Manager Local installation owns the Windows Agent.")
{
}
