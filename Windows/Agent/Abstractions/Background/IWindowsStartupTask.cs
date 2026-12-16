using PasswordManagerLocal.Windows.Agent.Background;

namespace PasswordManagerLocal.Windows.Agent.Abstractions.Background;

public interface IWindowsStartupTask
{
    Task<WindowsStartupTaskState> ReadAsync(CancellationToken cancellationToken);


    Task<WindowsStartupTaskState> RequestEnableAsync(CancellationToken cancellationToken);


    Task DisableAsync(CancellationToken cancellationToken);
}
