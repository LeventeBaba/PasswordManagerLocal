namespace PasswordManagerLocal.Common.Frontend.ViewModels.Pages.Profile;

public abstract class ProfileMainPageViewModel(ProfileViewModel owner)
{
    public ProfileViewModel Owner { get; } = owner;
}
