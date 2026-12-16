using PasswordManagerLocal.Windows.IPC.Server;

namespace PasswordManagerLocal.Windows.Tests.Fakes.Frontend;

internal sealed class DelegateUiActivationRequestSink : IUiActivationRequestSink
{
    private readonly Func<UiActivationRequestDto, CancellationToken, Task<bool>> _callback;

    public DelegateUiActivationRequestSink(
        Func<UiActivationRequestDto, CancellationToken, Task<bool>> callback)
    {
        _callback = callback;
    }




    public Task<bool> RequestActivationAsync(
        UiActivationRequestDto request,
        CancellationToken cancellationToken) =>
        _callback(request, cancellationToken);
}
