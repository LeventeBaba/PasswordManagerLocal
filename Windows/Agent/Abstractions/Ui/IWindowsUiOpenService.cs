using PasswordManagerLocal.Windows.IPC.Contracts;
using PasswordManagerLocal.Windows.Agent.Ui;

namespace PasswordManagerLocal.Windows.Agent.Abstractions.Ui;

public interface IWindowsUiOpenService
{
    Task<UiOpenResult> OpenAsync(
        UiActivationReason reason,
        CancellationToken cancellationToken = default);
}
