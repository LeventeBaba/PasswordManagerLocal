using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Architecture;

[TestClass]
public sealed class EndpointRpcSeparationArchitectureTests
{
    [TestMethod]
    public void EndpointRpcProductionProjectsHaveOneWayDependencies()
    {
        var root = TestRepository.Root;
        var contracts = ProjectReferenceNames(Project(root, "Windows", "EndpointRpc", "Contracts", "PasswordManagerLocal.Windows.EndpointRpc.Contracts.csproj"));
        var client = ProjectReferenceNames(Project(root, "Windows", "EndpointRpc", "Client", "PasswordManagerLocal.Windows.EndpointRpc.Client.csproj"));
        var server = ProjectReferenceNames(Project(root, "Windows", "EndpointRpc", "Server", "PasswordManagerLocal.Windows.EndpointRpc.Server.csproj"));

        CollectionAssert.AreEquivalent(
            new[]
            {
                "PasswordManagerLocal.Common.Core.csproj"
            },
            contracts);
        CollectionAssert.Contains(client, "PasswordManagerLocal.Windows.EndpointRpc.Contracts.csproj");
        CollectionAssert.Contains(client, "PasswordManagerLocal.Common.Core.csproj");
        CollectionAssert.Contains(client, "PasswordManagerLocal.Windows.Ipc.csproj");
        CollectionAssert.DoesNotContain(client, "PasswordManagerLocal.Common.Backend.csproj");
        CollectionAssert.DoesNotContain(client, "PasswordManagerLocal.Windows.EndpointRpc.Server.csproj");

        CollectionAssert.Contains(server, "PasswordManagerLocal.Windows.EndpointRpc.Contracts.csproj");
        CollectionAssert.Contains(server, "PasswordManagerLocal.Common.Backend.csproj");
        CollectionAssert.Contains(server, "PasswordManagerLocal.Common.Core.csproj");
        CollectionAssert.Contains(server, "PasswordManagerLocal.Windows.Ipc.csproj");
        CollectionAssert.DoesNotContain(server, "PasswordManagerLocal.Windows.EndpointRpc.Client.csproj");
    }


    [TestMethod]
    public void WindowsFrontendTransitiveGraphContainsNoBackendOrServerProject()
    {
        var root = TestRepository.Root;
        var frontend = Project(root, "Windows", "Frontend", "PasswordManagerLocal.Windows.Frontend.csproj");
        var closure = GetTransitiveProjectClosure(frontend)
            .Select(Path.GetFileName)
            .ToArray();

        CollectionAssert.Contains(closure, "PasswordManagerLocal.Common.Frontend.csproj");
        CollectionAssert.Contains(closure, "PasswordManagerLocal.Common.Core.csproj");
        CollectionAssert.Contains(closure, "PasswordManagerLocal.Windows.EndpointRpc.Client.csproj");
        CollectionAssert.Contains(closure, "PasswordManagerLocal.Windows.EndpointRpc.Contracts.csproj");
        CollectionAssert.DoesNotContain(closure, "PasswordManagerLocal.Common.Backend.csproj");
        CollectionAssert.DoesNotContain(closure, "PasswordManagerLocal.Windows.Agent.csproj");
        CollectionAssert.DoesNotContain(closure, "PasswordManagerLocal.Windows.EndpointRpc.Server.csproj");
    }


    [TestMethod]
    public void WindowsAgentOwnsEndpointServerAndBackendDependencies()
    {
        var root = TestRepository.Root;
        var agent = Project(root, "Windows", "Agent", "PasswordManagerLocal.Windows.Agent.csproj");
        var closure = GetTransitiveProjectClosure(agent)
            .Select(Path.GetFileName)
            .ToArray();

        CollectionAssert.Contains(closure, "PasswordManagerLocal.Windows.EndpointRpc.Server.csproj");
        CollectionAssert.Contains(closure, "PasswordManagerLocal.Windows.EndpointRpc.Contracts.csproj");
        CollectionAssert.Contains(closure, "PasswordManagerLocal.Common.Backend.csproj");
        CollectionAssert.DoesNotContain(closure, "PasswordManagerLocal.Windows.Backend.csproj");
        CollectionAssert.DoesNotContain(closure, "PasswordManagerLocal.Windows.EndpointRpc.Client.csproj");
        CollectionAssert.DoesNotContain(closure, "PasswordManagerLocal.Common.Frontend.csproj");

        var packages = XDocument.Load(agent).Descendants("PackageReference")
            .Select(reference => (string?)reference.Attribute("Include"))
            .OfType<string>()
            .ToArray();
        CollectionAssert.Contains(packages, "System.Security.Cryptography.ProtectedData");
    }


    [TestMethod]
    public void FrontendAndEndpointClientSourcesDoNotImportBackendNamespaces()
    {
        var root = TestRepository.Root;
        var sourceRoots = new[]
        {
            Path.Combine(root, "Common", "Frontend"),
            Path.Combine(root, "Windows", "Frontend"),
            Path.Combine(root, "Windows", "EndpointRpc", "Contracts"),
            Path.Combine(root, "Windows", "EndpointRpc", "Client")
        };

        var violations = sourceRoots
            .SelectMany(directory => TestRepository.EnumerateProductionFiles(directory, "*.cs"))
            .Where(path => File.ReadAllText(path).Contains(
                "PasswordManagerLocal.Common.Backend",
                StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(root, path))
            .ToArray();

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }


    [TestMethod]
    public void EndpointRpcContractsSourcesDoNotReferenceClientOrServerAssemblies()
    {
        var root = TestRepository.Root;
        var contractsRoot = Path.Combine(root, "Windows", "EndpointRpc", "Contracts");
        var violations = TestRepository.EnumerateProductionFiles(contractsRoot, "*.cs")
            .Where(path =>
            {
                var source = File.ReadAllText(path);
                return source.Contains(
                           "PasswordManagerLocal.Windows.EndpointRpc.Client",
                           StringComparison.Ordinal) ||
                       source.Contains(
                           "PasswordManagerLocal.Windows.EndpointRpc.Server",
                           StringComparison.Ordinal) ||
                       source.Contains("new Client.", StringComparison.Ordinal) ||
                       source.Contains("new Server.", StringComparison.Ordinal);
            })
            .Select(path => Path.GetRelativePath(root, path))
            .ToArray();

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }


    [TestMethod]
    public void FrontendTrimmerRootsExcludeBackendAndSqliteAssemblies()
    {
        var project = XDocument.Load(Project(
            TestRepository.Root,
            "Windows",
            "Frontend",
            "PasswordManagerLocal.Windows.Frontend.csproj"));
        var roots = project.Descendants("TrimmerRootAssembly")
            .Select(element => element.Attribute("Include")?.Value ?? string.Empty)
            .ToArray();

        CollectionAssert.Contains(roots, "PasswordManagerLocal.Windows.EndpointRpc.Client");
        CollectionAssert.Contains(roots, "PasswordManagerLocal.Windows.EndpointRpc.Contracts");
        Assert.IsFalse(roots.Any(root =>
            root.Contains("Backend", StringComparison.Ordinal) ||
            root.Contains("Sqlite", StringComparison.Ordinal)));
    }


    [TestMethod]
    public void FirewallUsesNativeApiSharedPortsAndTheSiblingAgentWithoutScripts()
    {
        var root = TestRepository.Root;
        var manager = File.ReadAllText(Project(root, "Windows", "Frontend", "Firewall", "WindowsFirewallPermissionManager.cs"));
        var setup = File.ReadAllText(Project(root, "Windows", "Frontend", "Firewall", "WindowsFirewallSetup.cs"));
        var service = File.ReadAllText(Project(root, "Windows", "Frontend", "Firewall", "WindowsFirewallConfigurationService.cs"));
        var native = File.ReadAllText(Project(root, "Windows", "Frontend", "Firewall", "WindowsFirewallPolicy.cs"));
        var com = File.ReadAllText(Project(root, "Windows", "Frontend", "Firewall", "WindowsFirewallComObject.cs"));
        StringAssert.Contains(service, "SyncProtocolDefaults.TcpPort");
        StringAssert.Contains(service, "SyncProtocolDefaults.DiscoveryUdpPort");
        StringAssert.Contains(setup, "WindowsExecutableNames.AgentExecutableFileName");
        StringAssert.Contains(manager, "Verb = \"runas\"");
        StringAssert.Contains(com, "CoCreateInstance");
        foreach (var source in new[] { manager, setup, service, native, com })
        {
            Assert.IsFalse(source.Contains("powershell.exe", StringComparison.OrdinalIgnoreCase));
            Assert.IsFalse(source.Contains("GetTempPath", StringComparison.Ordinal));
            Assert.IsFalse(source.Contains("Environment.ProcessPath", StringComparison.Ordinal));
            Assert.IsFalse(source.Contains("BackendDebugLog", StringComparison.Ordinal));
            Assert.IsFalse(source.Contains("SyncConstants", StringComparison.Ordinal));
        }
        Assert.IsFalse(File.Exists(Project(root, "Tools", "ConfigureWindowsFirewall.ps1")));
        Assert.IsFalse(File.Exists(Project(root, "Tools", "ConfigureWindowsFirewall.bat")));
    }


    [TestMethod]
    [DataRow("Requests", "Request")]
    [DataRow("Responses", "Response")]
    public void EndpointRpcPayloadFilesUseTheirExpectedFolderAndSuffix(string folder, string suffix)
    {
        var projectRoot = Path.Combine(TestRepository.Root, "Windows", "EndpointRpc", "Contracts");
        var folderPrefix = folder + Path.DirectorySeparatorChar;
        var violations = TestRepository.EnumerateProductionFiles(projectRoot, "*")
            .Select(path => Path.GetRelativePath(projectRoot, path))
            .Where(path => path.StartsWith(folderPrefix, StringComparison.Ordinal) !=
                Path.GetFileNameWithoutExtension(path).EndsWith(suffix, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }


    private static string[] ProjectReferenceNames(string projectPath) =>
        TestRepository.ReadProjectReferences(projectPath)
            .Select(path => Path.GetFileName(TestRepository.ResolveProjectReference(projectPath, path))
                ?? throw new InvalidDataException($"Project reference has no file name: {path}"))
            .ToArray();


    private static HashSet<string> GetTransitiveProjectClosure(string rootProject)
    {
        var closure = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>();
        pending.Push(Path.GetFullPath(rootProject));

        while (pending.TryPop(out var project))
        {
            if (!closure.Add(project))
                continue;

            foreach (var reference in RuntimeProjectReferences(project))
            {
                var referencedProject = TestRepository.ResolveProjectReference(project, reference);
                if (File.Exists(referencedProject))
                    pending.Push(referencedProject);
            }
        }

        return closure;
    }


    private static IEnumerable<string> RuntimeProjectReferences(string projectPath) =>
        XDocument.Load(projectPath)
            .Descendants("ProjectReference")
            .Where(element => !string.Equals(
                element.Attribute("ReferenceOutputAssembly")?.Value,
                "false",
                StringComparison.OrdinalIgnoreCase))
            .Select(element => element.Attribute("Include")?.Value)
            .OfType<string>();


    private static string Project(string root, params string[] parts) =>
        Path.Combine(new[] { root }.Concat(parts).ToArray());
}
