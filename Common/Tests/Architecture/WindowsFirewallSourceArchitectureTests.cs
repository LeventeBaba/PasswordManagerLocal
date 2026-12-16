using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Architecture;

[TestClass]
public sealed class WindowsFirewallSourceArchitectureTests
{
    [TestMethod]
    public void ElevatedModeExitsBeforeAnyUserDataInstanceAgentOrUiStartup()
    {
        var source = Read("Windows", "Frontend", "Program.cs");
        var helper = source.IndexOf("Firewall.WindowsFirewallSetup.Run()", StringComparison.Ordinal);
        Assert.IsTrue(helper >= 0);
        foreach (var marker in new[] { "new WindowsApplicationDataPathProvider()", "new FileProcessInstanceLock(",
                     "new WindowsAgentControlConnection(", "BuildAvaloniaApp(frontendContext)" })
            Assert.IsTrue(helper < source.IndexOf(marker, StringComparison.Ordinal), marker);
        StringAssert.Contains(source, "args.Length == 1");
        StringAssert.Contains(source, "Firewall.WindowsFirewallSetup.InvalidArgumentsExitCode");
        StringAssert.Contains(source, "Environment.ExitCode");
    }


    [TestMethod]
    public void OldSavedStatusCannotBypassLiveFirewallChecks()
    {
        var source = Read("Common", "Frontend", "Services", "Firewall", "FirewallPermissionStartupPrompt.cs");
        Assert.IsFalse(source.Contains("WindowsFirewallConfigurationStore.IsConfigured()", StringComparison.Ordinal));
        StringAssert.Contains(source, "await CheckFirewallAsync(ct)");
    }


    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine(
        new[] { TestRepository.Root }.Concat(parts).ToArray()));
}
