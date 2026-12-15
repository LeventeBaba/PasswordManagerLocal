using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Contracts.Models.Preferences;
using PasswordManagerLocal.Windows.Agent.Localization;
using System.Runtime.CompilerServices;

namespace PasswordManagerLocal.Windows.Tests.IPC.Dependency;

[TestClass]
public sealed class AgentLocalizationArchitectureTests
{
    [TestMethod]
    public void EverySupportedLanguageHasExactlyOneDeterministicallyMappedAgentResource()
    {
        var directory = Path.Combine(
            GetRepositoryRoot(), "Windows", "Agent", "Assets", "Localization");
        var expected = Enum.GetValues<AppLanguage>()
            .Select(EmbeddedAgentLocalizationResourceLoader.GetFileName)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();
        var actual = Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly)
            .Select(Path.GetFileName)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();

        CollectionAssert.AreEqual(expected, actual);
        Assert.AreEqual(expected.Length, expected.Distinct(StringComparer.Ordinal).Count());
    }

    private static string GetRepositoryRoot([CallerFilePath] string sourceFilePath = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourceFilePath)!, "..", "..", ".."));
}
