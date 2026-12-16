using PasswordManagerLocal.Windows.IPC.Contracts;

namespace PasswordManagerLocal.Windows.IPC.Abstractions;

public interface IWindowsUiActivationClient
{
    Task<UiActivationResult> TryActivateAsync(
        UiActivationRequestDto request,
        CancellationToken cancellationToken = default);
}
