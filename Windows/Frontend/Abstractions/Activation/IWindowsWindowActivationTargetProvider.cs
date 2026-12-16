namespace PasswordManagerLocal.Windows.Frontend.Abstractions.Activation;

public interface IWindowsWindowActivationTargetProvider
{
    IWindowsWindowActivationTarget? GetTarget();
}
