using PasswordManagerLocal.Windows.Frontend.Abstractions;
using PasswordManagerLocal.Windows.Frontend.Firewall;

namespace PasswordManagerLocal.Windows.Tests.Fakes.Platform;

internal sealed class FakeWindowsFirewallPolicy : IWindowsFirewallPolicy
{
    internal int CurrentProfiles { get; init; } = 2;
    internal int ModifyState { get; init; }
    internal List<WindowsFirewallProfile> Profiles { get; } =
        [new(1, true, false, 1), new(2, true, false, 1), new(4, true, false, 1)];
    internal List<WindowsFirewallRule> Rules { get; } = [];
    internal int Writes { get; private set; }
    internal int Removes { get; private set; }
    internal int? FailAtWrite { get; set; }
    public WindowsFirewallSnapshot Read() => new(CurrentProfiles, ModifyState, Profiles.ToArray(), Rules.ToArray());


    public void Add(WindowsFirewallRule rule)
    {
        Writes++;
        if (Writes == FailAtWrite)
            throw new IOException("Simulated firewall write failure.");
        Rules.Add(rule);
    }


    public void Remove(string name)
    {
        Removes++;
        Rules.RemoveAll(rule => rule.Name == name);
    }


    public void Dispose() { }
}
