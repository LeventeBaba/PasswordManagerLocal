using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Text.Json;
using System.Text.RegularExpressions;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Architecture;

[TestClass]
public sealed class AgentLocalizationSourceArchitectureTests
{
    [TestMethod]
    public void AgentLocalizationDoesNotReadThemeOrFrontendLocalization()
    {
        var agentDirectory = Path.Combine(TestRepository.Root, "Windows", "Agent");
        var source = ReadSources(agentDirectory);

        Assert.IsFalse(source.Contains("AppThemeId", StringComparison.Ordinal));
        Assert.IsFalse(source.Contains("preferences.Theme", StringComparison.Ordinal));
        Assert.IsFalse(source.Contains("LocalizationManager", StringComparison.Ordinal));
        Assert.IsFalse(source.Contains("Common.Frontend", StringComparison.Ordinal));
        Assert.IsFalse(source.Contains("Avalonia", StringComparison.Ordinal));
        Assert.IsFalse(source.Contains("System.Windows.Forms", StringComparison.Ordinal));
    }

    [TestMethod]
    public void LocalizationAddsNoPollingWatcherOrRecurringTimer()
    {
        var root = TestRepository.Root;
        var source = string.Join(
            Environment.NewLine,
            ReadSources(Path.Combine(root, "Windows", "Agent", "Localization")),
            ReadSources(Path.Combine(root, "Windows", "Agent", "Preferences")));

        Assert.IsFalse(source.Contains("FileSystemWatcher", StringComparison.Ordinal));
        Assert.IsFalse(source.Contains("PeriodicTimer", StringComparison.Ordinal));
        Assert.IsFalse(source.Contains("System.Threading.Timer", StringComparison.Ordinal));
        Assert.IsFalse(source.Contains("Task.Delay", StringComparison.Ordinal));
        Assert.IsFalse(source.Contains("Thread.Sleep", StringComparison.Ordinal));
    }

    [TestMethod]
    public void NativeTrayUsesCurrentLocalizedTextAndDestroysEveryOnDemandMenu()
    {
        var tray = File.ReadAllText(Path.Combine(
            TestRepository.Root, "Windows", "Agent", "Tray", "WindowsNativeTrayIconAdapter.cs"));

        StringAssert.Contains(tray, "Publish(ContextMenuOpening)");
        StringAssert.Contains(tray, "var text = _text");
        StringAssert.Contains(tray, "text.OpenLabel");
        StringAssert.Contains(tray, "text.ExitLabel");
        StringAssert.Contains(tray, "NimModify");
        StringAssert.Contains(tray, "NifTip");
        StringAssert.Contains(tray, "CreatePopupMenu");
        StringAssert.Contains(tray, "DestroyMenu(menu)");
        Assert.IsFalse(tray.Contains("static readonly WindowsAgentTrayText", StringComparison.Ordinal));
    }

    [TestMethod]
    public void AgentSourceDoesNotContainLocalizedUserVisibleResourceValues()
    {
        var root = TestRepository.Root;
        var source = ReadSources(Path.Combine(root, "Windows", "Agent"));
        foreach (var file in Directory.EnumerateFiles(
            Path.Combine(root, "Windows", "Agent", "Assets", "Localization"),
            "*.json"))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            foreach (var property in document.RootElement.EnumerateObject())
            {
                var value = property.Value.GetString()!;
                var escapedValue = value
                    .Replace("\\", "\\\\", StringComparison.Ordinal)
                    .Replace("\"", "\\\"", StringComparison.Ordinal);
                var csharpLiteral = "\"" + escapedValue + "\"";
                Assert.IsFalse(
                    source.Contains(csharpLiteral, StringComparison.Ordinal),
                    $"Localized value remains hard-coded in Agent source: {property.Name}");
            }
        }
    }

    [TestMethod]
    public void AgentUiSurfacesDoNotReceiveHardCodedStringLiterals()
    {
        var source = ReadSources(Path.Combine(TestRepository.Root, "Windows", "Agent"));
        var forbiddenPatterns = new[]
        {
            "WindowsNativeMessageBox\\.ShowError\\s*\\(\\s*\"",
            "(?:ShowErrorAsync|ShowExitFailureAsync|MarkFailed)\\s*\\(\\s*\"",
            "SafeMessage\\s*:\\s*\"",
            "(?:Info|InfoTitle|Tip)\\s*=\\s*\"",
            "AppendMenu\\s*\\([^,\\r\\n]+,[^,\\r\\n]+,[^,\\r\\n]+,\\s*\"",
            "new\\s+Ipc(?:Error|FailureDto)\\s*\\([^;]*?\""
        };

        foreach (var pattern in forbiddenPatterns)
        {
            Assert.IsFalse(
                Regex.IsMatch(source, pattern, RegexOptions.Singleline | RegexOptions.CultureInvariant),
                $"An Agent UI/safe-message surface still receives a hard-coded string literal: {pattern}");
        }
    }

    private static string ReadSources(string directory) =>
        string.Join(
            Environment.NewLine,
            TestRepository.EnumerateProductionFiles(directory, "*.cs")
                .Select(File.ReadAllText));
}
