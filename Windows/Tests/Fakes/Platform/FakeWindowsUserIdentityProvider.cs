using PasswordManagerLocal.Windows.IPC.Coordination;

namespace PasswordManagerLocal.Windows.Tests.Fakes.Platform;

internal sealed class FakeWindowsUserIdentityProvider : IWindowsUserIdentityProvider
{
    private readonly string _identifier;

    public FakeWindowsUserIdentityProvider(string identifier)
    {
        _identifier = identifier;
    }




    public string GetStableUserIdentifier() => _identifier;
}
