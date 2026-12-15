namespace PasswordManagerLocal.Common.Frontend.ViewModels.Pages.Profile.Transitions;

public abstract class ProfilePaneTransitionViewModel
{
    protected ProfilePaneTransitionViewModel(ProfileViewModel owner)
    {
        Owner = owner;
    }

    public ProfileViewModel Owner { get; }
}
