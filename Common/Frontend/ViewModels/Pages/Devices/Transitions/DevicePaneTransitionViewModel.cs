using PasswordManagerLocal.Common.Frontend.ViewModels.Pages.Profile;

namespace PasswordManagerLocal.Common.Frontend.ViewModels.Pages.Devices.Transitions;

public abstract class DevicePaneTransitionViewModel
{
    protected DevicePaneTransitionViewModel(ProfileViewModel owner)
    {
        Owner = owner;
    }

    public ProfileViewModel Owner { get; }
}
