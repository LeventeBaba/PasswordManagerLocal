using PasswordManagerLocal.Common.Frontend.ViewModels.Pages.Profile;

namespace PasswordManagerLocal.Common.Frontend.ViewModels.Pages.Devices.Transitions;

public sealed class DeviceAddPaneTransitionViewModel : DevicePaneTransitionViewModel
{
    public DeviceAddPaneTransitionViewModel(ProfileViewModel owner)
        : base(owner)
    {
    }
}
