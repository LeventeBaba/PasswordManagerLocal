using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using System.ComponentModel;
using PasswordManagerLocal.Common.Frontend.ViewModels;
using PasswordManagerLocal.Common.Frontend.Views;
using PasswordManagerLocal.Common.Frontend.ViewModels.Shell;

namespace PasswordManagerLocal.Common.Frontend.Views.Behaviors;

internal sealed class MainViewKeyboardHandler
{
    private readonly MainView _view;

    public MainViewKeyboardHandler(MainView view)
    {
        _view = view;
    }




    public async Task HandleTopLevelKeyDownAsync(KeyEventArgs e)
    {
        if (await TryHandleConfirmationShortcutAsync(e))
            return;

        if (e.Handled
            || OperatingSystem.IsAndroid()
            || e.Key != Key.Escape
            || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        e.Handled = true;
        await _view.HandleBackRequestAsync();
    }


    public async Task HandleKeyDownAsync(KeyEventArgs e)
    {
        if (e.Handled)
            return;

        if (!OperatingSystem.IsAndroid()
            && e.Key == Key.Escape
            && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            await _view.HandleBackRequestAsync();
            return;
        }

        if ((e.KeyModifiers & KeyModifiers.Control) != KeyModifiers.Control || e.Source is not Control sourceControl)
            return;

        var textBox = TextBoxClipboardHandler.FindSourceTextBox(sourceControl);
        if (textBox is null)
            return;

        if (e.Key == Key.C)
            await TextBoxClipboardHandler.CopySelectedTextAsync(textBox, e, _view.PlatformServices?.Clipboard);
        else if (e.Key == Key.X)
            await TextBoxClipboardHandler.CutSelectedTextAsync(textBox, e, _view.PlatformServices?.Clipboard);
    }


    public async Task HandleCopyingToClipboardAsync(RoutedEventArgs e)
    {
        if (!e.Handled && e.Source is TextBox textBox)
            await TextBoxClipboardHandler.CopySelectedTextAsync(textBox, e, _view.PlatformServices?.Clipboard);
    }


    public async Task HandleCuttingToClipboardAsync(RoutedEventArgs e)
    {
        if (!e.Handled && e.Source is TextBox textBox)
            await TextBoxClipboardHandler.CutSelectedTextAsync(textBox, e, _view.PlatformServices?.Clipboard);
    }


    private async Task<bool> TryHandleConfirmationShortcutAsync(KeyEventArgs e)
    {
        if (!OperatingSystem.IsWindows()
            || e.Handled
            || e.Key != Key.Enter
            || e.KeyModifiers != KeyModifiers.None
            || _view.DataContext is not MainViewModel viewModel
            || !viewModel.HasConfirmableDialogOpen)
        {
            return false;
        }

        // Respect the focused button, especially Cancel. A global Enter shortcut
        // must not approve a change when the user is activating another action.
        if (e.Source is Control source &&
            (source is Button || source.GetVisualAncestors().OfType<Button>().Any()))
            return false;

        // Mark the routed event handled before awaiting so the focused control cannot
        // also process Enter while the confirmation operation is running.
        e.Handled = true;
        await viewModel.ConfirmOpenDialogAsync();
        return true;
    }


    internal async Task<bool> HandleBackRequestCoreAsync()
    {
        // Android Back dismisses the input pane before navigating or cancelling a draft.
        if (OperatingSystem.IsAndroid() && TopLevel.GetTopLevel(_view) is { } topLevel
            && topLevel.InputPane?.State == InputPaneState.Open)
        {
            topLevel.FocusManager?.Focus(null);
            _view.PlatformServices?.Keyboard.Hide();
            return true;
        }

        if (_view.DataContext is not MainViewModel viewModel)
            return true;

        if (await viewModel.TryNavigateBackAsync())
            return true;

        if (!OperatingSystem.IsWindows())
            return false;

        if (viewModel.IsAuthenticated)
        {
            if (await ShowConfirmationDialogAsync(
                    viewModel,
                    () => viewModel.LogoutConfirmationTitle,
                    () => viewModel.LogoutConfirmationMessage,
                    () => viewModel.YesLabel,
                    () => viewModel.NoLabel))
            {
                await viewModel.RequestLogoutAsync();
            }

            return true;
        }

        if (await ShowConfirmationDialogAsync(
                viewModel,
                () => viewModel.ExitConfirmationTitle,
                () => viewModel.ExitConfirmationMessage,
                () => viewModel.YesLabel,
                () => viewModel.NoLabel))
        {
            (TopLevel.GetTopLevel(_view) as Window)?.Close();
        }

        return true;
    }


    private async Task<bool> ShowConfirmationDialogAsync(
        MainViewModel viewModel,
        Func<string> title,
        Func<string> message,
        Func<string> yesLabel,
        Func<string> noLabel)
    {
        if (TopLevel.GetTopLevel(_view) is not Window owner)
            return false;

        var dialog = new ConfirmationDialog(title(), message(), yesLabel(), noLabel());
        viewModel.PlatformServices.TryProtectWindowFromCapture?.Invoke(dialog);
        PropertyChangedEventHandler languageChanged = (_, args) =>
        {
            if (args.PropertyName == nameof(MainViewModel.CurrentLanguage))
                dialog.UpdateContent(title(), message(), yesLabel(), noLabel());
        };
        viewModel.PropertyChanged += languageChanged;
        try
        {
            return await dialog.ShowDialog<bool?>(owner) == true;
        }
        finally
        {
            viewModel.PropertyChanged -= languageChanged;
        }
    }
}
