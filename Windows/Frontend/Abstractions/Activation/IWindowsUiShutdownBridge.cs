namespace PasswordManagerLocal.Windows.Frontend.Abstractions.Activation;

public interface IWindowsUiShutdownBridge
{
    Task<bool> ShutdownAsync(CancellationToken cancellationToken = default);
}
