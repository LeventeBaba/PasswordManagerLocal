namespace PasswordManagerLocal.Windows.Frontend.Abstractions.Activation;

public interface IWindowsUiActivationServerLifetime : IAsyncDisposable
{
    void RequestStop();
}
