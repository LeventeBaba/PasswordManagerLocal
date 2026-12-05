using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PasswordManagerLocal.Windows.Tests.IPC.Packaging;

[TestClass]
public sealed class WindowsStorePublicationArchitectureTests
{
    [TestMethod]
    public void ManifestStartupTaskMatchesTheRuntimeAdapterAndStartsOnlyTheBackgroundRole()
    {
        var root = GetRepositoryRoot();
        var document = XDocument.Load(Path.Combine(root, "Windows", "MicrosoftStore", "AppxManifest.template.xml"));
        XNamespace desktop = "http://schemas.microsoft.com/appx/manifest/desktop/windows10";
        XNamespace uap10 = "http://schemas.microsoft.com/appx/manifest/uap/windows10/10";
        var task = document.Descendants(desktop + "StartupTask").Single();
        var source = File.ReadAllText(Path.Combine(root, "Windows", "Agent", "Background", "WindowsManifestStartupTask.cs"));
        var runtimeId = Regex.Match(source, "const string TaskId = \"([^\"]+)\"").Groups[1].Value;
        Assert.IsFalse(string.IsNullOrWhiteSpace(runtimeId));
        Assert.AreEqual(runtimeId, (string?)task.Attribute("TaskId"));
        Assert.AreEqual("false", (string?)task.Attribute("Enabled"));
        Assert.AreEqual("--agent --background", (string?)task.Parent!.Attribute(uap10 + "Parameters"));
        Assert.AreEqual("PasswordManagerLocal.exe", (string?)task.Parent.Attribute("Executable"));
    }

    [TestMethod]
    public void ManifestDeclaresMediumIntegrityDesktopAndOnlyTheRequiredRestrictedCapability()
    {
        var document = XDocument.Load(Path.Combine(GetRepositoryRoot(), "Windows", "MicrosoftStore", "AppxManifest.template.xml"));
        XNamespace package = "http://schemas.microsoft.com/appx/manifest/foundation/windows10";
        XNamespace uap10 = "http://schemas.microsoft.com/appx/manifest/uap/windows10/10";
        XNamespace restricted = "http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities";
        var application = document.Descendants(package + "Application").Single();
        Assert.AreEqual("packagedClassicApp", (string?)application.Attribute(uap10 + "RuntimeBehavior"));
        Assert.AreEqual("mediumIL", (string?)application.Attribute(uap10 + "TrustLevel"));
        CollectionAssert.AreEqual(new[] { "runFullTrust" }, document.Descendants(restricted + "Capability")
            .Select(element => (string?)element.Attribute("Name")).ToArray());
    }

    private static string GetRepositoryRoot([CallerFilePath] string sourceFilePath = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourceFilePath)!, "..", "..", ".."));
}
