using PasswordManagerLocal.Windows.Frontend.Abstractions.Activation;

namespace PasswordManagerLocal.Windows.Tests.Frontend.Activation;

internal sealed class RecordingWindowActivationBridge : IWindowsWindowActivationBridge
{
    public int Calls { get; private set; }
    public bool WaitForCancellation { get; init; }
    public CancellationToken LastToken { get; private set; }
    public async Task<bool> ActivateAsync(CancellationToken cancellationToken = default)
    {
        Calls++;
        LastToken = cancellationToken;
        if (WaitForCancellation)
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        return true;
    }
}
