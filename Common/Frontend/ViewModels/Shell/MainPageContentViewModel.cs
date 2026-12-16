namespace PasswordManagerLocal.Common.Frontend.ViewModels.Shell;

public sealed class MainPageContentViewModel
{
    public MainPageContentViewModel(ViewModelBase pageViewModel)
    {
        PageViewModel = pageViewModel;
    }

    public ViewModelBase PageViewModel { get; }
}
