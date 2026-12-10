using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Contracts.Constants;
using PasswordManagerLocal.Common.Contracts.Preferences;
using System.Reflection;
using System.Xml.Linq;

namespace PasswordManagerLocal.Common.Tests.Architecture;

[TestClass]
public sealed class ApplicationPreferencesArchitectureTests
{
    [TestMethod]
    public void AuthoritativeContractContainsOnlyVersionLanguageThemeAndInterfaceAnimations()
    {
        var properties = typeof(ApplicationPreferences)
            .GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Select(property => property.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();

        CollectionAssert.AreEqual(
            new[] { "InterfaceAnimationsEnabled", "Language", "SchemaVersion", "Theme" },
            properties);
    }


    [TestMethod]
    public void ExactlyOneAuthoritativeApplicationPreferencesContractIsDeclared()
    {
        var declarations = Directory.EnumerateFiles(
                TestRepository.Root,
                "*.cs",
                SearchOption.AllDirectories)
            .Where(path => !path.Contains(".Test", StringComparison.Ordinal))
            .Where(path => !path.Contains(
                $"{Path.DirectorySeparatorChar}Tests.",
                StringComparison.Ordinal))
            .Where(path => !path.Contains(
                $"{Path.DirectorySeparatorChar}Tests{Path.DirectorySeparatorChar}",
                StringComparison.Ordinal))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(File.ReadAllText)
            .Count(source => source.Contains(
                "public sealed record ApplicationPreferences",
                StringComparison.Ordinal));

        Assert.AreEqual(1, declarations);
    }

    [TestMethod]
    public void PreferencesInfrastructureReferencesOnlyContractsProject()
    {
        var references = TestRepository.ReadProjectReferences(Path.Combine(
            TestRepository.Root, "Common", "Preferences", "PasswordManagerLocal.Common.Preferences.csproj"));

        CollectionAssert.AreEqual(
            new[] { @"..\Contracts\PasswordManagerLocal.Common.Contracts.csproj" },
            references);
    }


    [TestMethod]
    public void ContractsPreferenceBoundaryRemainsPlatformNeutral()
    {
        var root = TestRepository.Root;
        var contractsProjectPath = Path.Combine(
            root,
            "Common",
            "Contracts",
            "PasswordManagerLocal.Common.Contracts.csproj");
        var project = XDocument.Load(contractsProjectPath);
        Assert.AreEqual(0, project.Descendants("ProjectReference").Count());
        Assert.AreEqual(0, project.Descendants("PackageReference").Count());

        var preferenceSources = Directory.EnumerateFiles(
                Path.Combine(root, "Common", "Contracts", "Preferences"),
                "*.cs",
                SearchOption.TopDirectoryOnly)
            .Select(File.ReadAllText);
        var combined = string.Join('\n', preferenceSources);
        foreach (var forbidden in new[]
        {
            "Avalonia",
            "System.Windows.Forms",
            "Microsoft.EntityFrameworkCore",
            "ReactiveUI",
            "using Android.",
            "System.IO",
            "JsonSerializer",
            "FileStream"
        })
        {
            Assert.IsFalse(combined.Contains(forbidden, StringComparison.Ordinal), forbidden);
        }
    }

    [TestMethod]
    public void DefaultsAreNotRedefinedByApplicationConsumers()
    {
        var root = TestRepository.Root;
        var consumerRoots = new[]
        {
            Path.Combine(root, "Common", "Frontend"),
            Path.Combine(root, "Windows", "Agent"),
            Path.Combine(root, "Android", "Frontend")
        };

        var combined = string.Join(
            '\n',
            consumerRoots.SelectMany(directory => Directory.EnumerateFiles(
                    directory,
                    "*.cs",
                    SearchOption.AllDirectories))
                .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                .Select(File.ReadAllText));

        Assert.IsFalse(combined.Contains("new ApplicationPreferences", StringComparison.Ordinal));
        Assert.IsFalse(combined.Contains("DetectDefaultLanguage", StringComparison.Ordinal));
    }

    [TestMethod]
    public void FrontendApplicationHasPublicParameterlessConstructorForXamlLoader()
    {
        var constructor = typeof(PasswordManagerLocal.Common.Frontend.App).GetConstructor(Type.EmptyTypes);

        Assert.IsNotNull(constructor);
    }

    [TestMethod]
    public void AgentReadsLanguageFromSharedPreferences()
    {
        var agentRoot = Path.Combine(TestRepository.Root, "Windows", "Agent");
        var sources = TestRepository.EnumerateProductionFiles(agentRoot, "*.cs");
        var combined = string.Join('\n', sources.Select(File.ReadAllText));

        Assert.IsTrue(combined.Contains("WindowsAgentApplicationPreferencesReader", StringComparison.Ordinal));
        Assert.IsTrue(combined.Contains("preferences.Language", StringComparison.Ordinal));
    }

    [TestMethod]
    public void BackgroundSyncAndFirewallConfigurationRemainSeparate()
    {
        var preferencesFile = ReadPublishedFileName(nameof(ApplicationFileNames.ApplicationPreferencesFileName));
        var backgroundSyncFile = ReadPublishedFileName(nameof(ApplicationFileNames.BackgroundSyncSettingsFileName));
        var firewallFile = ReadPublishedFileName(nameof(ApplicationFileNames.WindowsFirewallConfigurationFileName));
        Assert.AreNotEqual(preferencesFile, backgroundSyncFile);
        Assert.AreNotEqual(preferencesFile, firewallFile);

        var preferencePropertyNames = typeof(ApplicationPreferences)
            .GetProperties()
            .Select(property => property.Name)
            .ToArray();
        CollectionAssert.DoesNotContain(preferencePropertyNames, "IsBackgroundSyncEnabled");
        CollectionAssert.DoesNotContain(preferencePropertyNames, "WindowsFirewallConfigured");
    }

    private static string ReadPublishedFileName(string fieldName) =>
        (string)(typeof(ApplicationFileNames).GetField(fieldName)?.GetRawConstantValue()
            ?? throw new InvalidOperationException($"Missing application file-name constant: {fieldName}."));
}
