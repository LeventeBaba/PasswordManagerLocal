using PasswordManagerLocal.Common.Frontend.ViewModels.Pages.Profile;

namespace PasswordManagerLocal.Common.Frontend.ViewModels.Pages.Devices.Transitions;

public sealed class DeviceDisconnectPaneTransitionViewModel : DevicePaneTransitionViewModel
{
    public DeviceDisconnectPaneTransitionViewModel(ProfileViewModel owner)
        : base(owner)
    {
    }
}
