namespace PasswordManagerLocal.Windows.IPC.Abstractions.Coordination;

public interface IWindowsUserIdentityProvider
{
    string GetStableUserIdentifier();
}
