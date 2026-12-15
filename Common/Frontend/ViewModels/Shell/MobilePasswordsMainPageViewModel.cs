using PasswordManagerLocal.Common.Frontend.ViewModels.Pages.Passwords;

namespace PasswordManagerLocal.Common.Frontend.ViewModels.Shell;

public sealed class MobilePasswordsMainPageViewModel : MobileMainPageViewModel
{
    public MobilePasswordsMainPageViewModel(PasswordsViewModel owner)
    {
        Owner = owner ?? throw new ArgumentNullException(nameof(owner));
    }

    public PasswordsViewModel Owner { get; }
}
