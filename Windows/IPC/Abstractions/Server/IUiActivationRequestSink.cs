using PasswordManagerLocal.Windows.IPC.Contracts;

namespace PasswordManagerLocal.Windows.IPC.Abstractions.Server;

public interface IUiActivationRequestSink
{
    Task<bool> RequestActivationAsync(
        UiActivationRequestDto request,
        CancellationToken cancellationToken);
}
