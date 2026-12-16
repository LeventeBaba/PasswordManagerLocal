using PasswordManagerLocal.Windows.Frontend.Abstractions.Activation;

namespace PasswordManagerLocal.Windows.Tests.Fakes.Frontend;

internal sealed class FakeWindowsWindowActivationTargetProvider : IWindowsWindowActivationTargetProvider
{
    public IWindowsWindowActivationTarget? Target { get; set; }
    public int GetTargetCount { get; private set; }

    public IWindowsWindowActivationTarget? GetTarget()
    {
        GetTargetCount++;
        return Target;
    }
}
