using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Models.Preferences;
using PasswordManagerLocal.Windows.Agent.Localization;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Windows.Tests.IPC.Dependency;

[TestClass]
public sealed class AgentLocalizationArchitectureTests
{
    [TestMethod]
    public void EverySupportedLanguageHasExactlyOneDeterministicallyMappedAgentResource()
    {
        var directory = Path.Combine(
            TestRepository.Root, "Windows", "Agent", "Assets", "Localization");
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
}
