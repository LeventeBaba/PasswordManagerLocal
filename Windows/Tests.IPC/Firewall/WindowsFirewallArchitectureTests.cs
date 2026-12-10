using System.Runtime.CompilerServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Windows.Frontend.Firewall;

namespace PasswordManagerLocal.Windows.Tests.IPC.Firewall;

[TestClass]
public sealed class WindowsFirewallArchitectureTests
{
    [TestMethod]
    public void ResetToolRecognizesEveryOwnedRuleAndNeverChangesGlobalPolicy()
    {
        var source = Read("Tools", "ResetWindowsFirewall.ps1");
        StringAssert.Contains(source, WindowsFirewallConfigurationService.RuleGroup);
        foreach (var name in WindowsFirewallConfigurationService.LegacyRuleNames)
            StringAssert.Contains(source, "'" + name + "'");
        foreach (var suffix in new[] { ".Tcp.In", ".Udp.In", ".Tcp.Out", ".Udp.Out" })
            StringAssert.Contains(source, "$ruleGroup" + suffix);
        StringAssert.Contains(source, "SupportsShouldProcess = $true");
        StringAssert.Contains(source, "$PSCmdlet.ShouldProcess(");
        StringAssert.Contains(source, "-PolicyStore PersistentStore");
        StringAssert.Contains(source, "-PolicyStore ActiveStore");
        StringAssert.Contains(source, "#Requires -RunAsAdministrator");
        Assert.IsFalse(source.Contains("Set-NetFirewallProfile", StringComparison.OrdinalIgnoreCase));
        Assert.IsFalse(source.Contains("netsh", StringComparison.OrdinalIgnoreCase));
    }

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine(
        new[] { GetRepositoryRoot() }.Concat(parts).ToArray()));

    private static string GetRepositoryRoot([CallerFilePath] string source = "")
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(source)!);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Directory.Packages.props")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
