using Avalonia;
using Avalonia.Media;

namespace PasswordManagerLocal.Common.Frontend.Views.Controls;

internal sealed class SharedAxisTransitionRun(Visual from, Visual to, CancellationTokenSource cancellation)
{
    private readonly ITransform? _fromTransform = from.RenderTransform;
    private readonly ITransform? _toTransform = to.RenderTransform;
    public CancellationTokenSource Cancellation { get; } = cancellation;

    public void Restore()
    {
        from.RenderTransform = _fromTransform;
        to.RenderTransform = _toTransform;
        from.IsVisible = false;
        to.IsVisible = true;
    }
}
