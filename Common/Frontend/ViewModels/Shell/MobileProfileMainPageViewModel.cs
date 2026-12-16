using PasswordManagerLocal.Common.Frontend.ViewModels.Pages.Profile;

namespace PasswordManagerLocal.Common.Frontend.ViewModels.Shell;

public sealed class MobileProfileMainPageViewModel : MobileMainPageViewModel
{
    public MobileProfileMainPageViewModel(ProfileViewModel owner)
    {
        Owner = owner ?? throw new ArgumentNullException(nameof(owner));
    }

    public ProfileViewModel Owner { get; }
}
