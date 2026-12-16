using PasswordManagerLocal.Common.Frontend.ViewModels.Pages.Profile;

namespace PasswordManagerLocal.Common.Frontend.ViewModels.Pages.Devices.Transitions;

public sealed class DeviceListPaneTransitionViewModel : DevicePaneTransitionViewModel
{
    public DeviceListPaneTransitionViewModel(ProfileViewModel owner)
        : base(owner)
    {
    }
}
