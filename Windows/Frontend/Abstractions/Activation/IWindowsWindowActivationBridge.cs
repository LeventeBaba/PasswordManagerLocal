namespace PasswordManagerLocal.Windows.Frontend.Abstractions.Activation;

public interface IWindowsWindowActivationBridge
{
    Task<bool> ActivateAsync(CancellationToken cancellationToken = default);
}
