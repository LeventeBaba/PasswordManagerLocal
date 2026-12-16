using PasswordManagerLocal.Windows.Agent.Ui;

namespace PasswordManagerLocal.Windows.Agent.Abstractions.Ui;

public interface IWindowsUiCloseService
{
    Task<WindowsUiCloseResult> RequestIntentionalShutdownAsync(
        CancellationToken cancellationToken = default);
}
