using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Models.Preferences;

namespace PasswordManagerLocal.Common.Tests.Architecture;

[TestClass]
public sealed class ThemeArchitectureTests
{
    [TestMethod]
    public void ThemeContractExposesDarkAndLight()
    {
        CollectionAssert.AreEqual(
            new[] { AppThemeId.Dark, AppThemeId.Light },
            Enum.GetValues<AppThemeId>());
    }


    [TestMethod]
    public void ThemeResourcesAreLoadedOnDemand()
    {
        var root = TestRepository.Root;
        var project = XDocument.Load(Path.Combine(
            root,
            "Common",
            "Frontend",
            "PasswordManagerLocal.Common.Frontend.csproj"));
        var broadAssetRule = project.Descendants("AvaloniaResource")
            .Single(item => item.Attribute("Include")?.Value == @"Assets\**");
        Assert.AreEqual(@"Assets\**\*.axaml", broadAssetRule.Attribute("Exclude")?.Value);

        var loader = File.ReadAllText(Path.Combine(
            root, "Common", "Frontend", "Theming", "AvaloniaAppThemeResourceLoader.cs"));
        StringAssert.Contains(loader, "Func<IResourceDictionary>");
        StringAssert.Contains(loader, "factory()");
        Assert.IsFalse(loader.Contains("static readonly", StringComparison.Ordinal));
        StringAssert.Contains(loader, "[AppThemeId.Dark] = static () => new DarkThemeResources()");
        StringAssert.Contains(loader, "[AppThemeId.Light] = static () => new LightThemeResources()");
    }


    [TestMethod]
    public void ThemeChangesDoNotRecreateFrontendGraphOrBlockLifecycleCallbacks()
    {
        var root = TestRepository.Root;
        var themingRoot = Path.Combine(root, "Common", "Frontend", "Theming");
        var themeSources = string.Join('\n', Directory.EnumerateFiles(
                themingRoot,
                "*.cs",
                SearchOption.AllDirectories)
            .Select(File.ReadAllText));
        var preferences = File.ReadAllText(Path.Combine(
            root, "Common", "Frontend", "Services", "Preferences", "UiPreferencesService.cs"));
        var activity = File.ReadAllText(Path.Combine(root, "Android", "Frontend", "MainActivity.cs"));
        var session = File.ReadAllText(Path.Combine(root, "Common", "Frontend", "FrontendUiSession.cs"));

        Assert.IsFalse(themeSources.Contains("new FrontendUiSession", StringComparison.Ordinal));
        Assert.IsFalse(preferences.Contains("new FrontendUiSession", StringComparison.Ordinal));
        Assert.IsFalse(themeSources.Contains("GetAwaiter().GetResult", StringComparison.Ordinal));
        Assert.IsFalse(preferences.Contains("GetAwaiter().GetResult", StringComparison.Ordinal));
        StringAssert.Contains(activity, "_ = DisposeSessionAsync(session)");
        StringAssert.Contains(session, "_uiPreferences?.Deactivate()");
        StringAssert.Contains(session, "await _uiPreferences.DisposeAsync()");
    }


    [TestMethod]
    public void WindowsAgentHasNoFrontendOrThemeResourceDependency()
    {
        var root = TestRepository.Root;
        var agentRoot = Path.Combine(root, "Windows", "Agent");
        var references = TestRepository.ReadProjectReferences(Path.Combine(agentRoot, "PasswordManagerLocal.Windows.Agent.csproj"));
        Assert.IsTrue(references.Any(reference => reference.EndsWith(
            "PasswordManagerLocal.Common.Core.csproj", StringComparison.OrdinalIgnoreCase)));
        Assert.IsFalse(references.Any(reference => reference.Contains("Common.Frontend", StringComparison.OrdinalIgnoreCase)));
        Assert.IsFalse(references.Any(reference => reference.Contains("Avalonia", StringComparison.OrdinalIgnoreCase)));

        var sources = string.Join('\n', TestRepository.EnumerateProductionFiles(agentRoot, "*.cs").Select(File.ReadAllText));
        Assert.IsFalse(sources.Contains("Avalonia", StringComparison.Ordinal));
        Assert.IsFalse(sources.Contains("AppThemeId", StringComparison.Ordinal));
        Assert.IsFalse(sources.Contains("preferences.Theme", StringComparison.Ordinal));
    }
}
