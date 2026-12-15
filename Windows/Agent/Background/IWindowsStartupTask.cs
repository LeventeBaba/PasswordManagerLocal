namespace PasswordManagerLocal.Windows.Agent.Background;

public interface IWindowsStartupTask
{
    Task<WindowsStartupTaskState> ReadAsync(CancellationToken cancellationToken);


    Task<WindowsStartupTaskState> RequestEnableAsync(CancellationToken cancellationToken);


    Task DisableAsync(CancellationToken cancellationToken);
}
