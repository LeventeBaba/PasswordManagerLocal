using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Media;
using Avalonia.Styling;

namespace PasswordManagerLocal.Common.Frontend.Views.Controls;

/// <summary>Short render-transform navigation, with no full-page opacity blending.</summary>
internal sealed class SharedAxisPageTransition : IPageTransition
{
    private SharedAxisTransitionRun? _activeRun;

    public async Task Start(Visual? from, Visual? to, bool forward, CancellationToken cancellationToken)
    {
        Cancel();
        if (cancellationToken.IsCancellationRequested || from is null || to is null)
        {
            if (from is not null)
                from.IsVisible = false;
            if (to is not null)
                to.IsVisible = true;
            return;
        }

        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var run = new SharedAxisTransitionRun(from, to, cancellation);
        _activeRun = run;
        var offset = Math.Max(from.Bounds.Width, to.Bounds.Width);
        if (!double.IsFinite(offset) || offset <= 0)
        {
            run.Restore();
            _activeRun = null;
            return;
        }

        var direction = forward ? 1d : -1d;
        from.RenderTransform = new TranslateTransform();
        to.RenderTransform = new TranslateTransform(direction * offset, 0);
        to.IsVisible = true;
        try
        {
            await Task.WhenAll(
                CreateAnimation(0, -direction * offset).RunAsync(from, cancellation.Token),
                CreateAnimation(direction * offset, 0).RunAsync(to, cancellation.Token));
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        finally
        {
            // A superseded run must never reset a presenter's newer animation.
            if (ReferenceEquals(_activeRun, run))
            {
                run.Restore();
                _activeRun = null;
            }
        }
    }


    public void Cancel()
    {
        if (_activeRun is not { } run)
            return;
        _activeRun = null;
        run.Cancellation.Cancel();
        run.Restore();
    }


    private static Animation CreateAnimation(double start, double end) => new()
    {
        Duration = TimeSpan.FromMilliseconds(240),
        Easing = new CubicEaseOut(),
        Children =
        {
            new KeyFrame
            {
                Cue = new Cue(0),
                Setters = { new Setter(TranslateTransform.XProperty, start) }
            },
            new KeyFrame
            {
                Cue = new Cue(1),
                Setters = { new Setter(TranslateTransform.XProperty, end) }
            }
        }
    };
}
