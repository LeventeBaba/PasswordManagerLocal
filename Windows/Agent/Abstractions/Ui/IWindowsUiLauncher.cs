using PasswordManagerLocal.Windows.Agent.Ui;

namespace PasswordManagerLocal.Windows.Agent.Abstractions.Ui;

public interface IWindowsUiLauncher
{
    Task<UiLaunchResult> LaunchAsync(CancellationToken cancellationToken = default);
}
