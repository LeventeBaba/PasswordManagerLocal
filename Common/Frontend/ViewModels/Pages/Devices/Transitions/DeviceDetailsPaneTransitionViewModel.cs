using PasswordManagerLocal.Common.Frontend.ViewModels.Pages.Profile;

namespace PasswordManagerLocal.Common.Frontend.ViewModels.Pages.Devices.Transitions;

public sealed class DeviceDetailsPaneTransitionViewModel : DevicePaneTransitionViewModel
{
    public DeviceDetailsPaneTransitionViewModel(ProfileViewModel owner)
        : base(owner)
    {
    }
}
