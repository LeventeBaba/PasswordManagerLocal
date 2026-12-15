using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Architecture;

[TestClass]
public sealed class RepositoryArchitectureGuardTests
{
    [TestMethod]
    public void CoreRemainsPlatformIndependentAndDependencyFree()
    {
        var projectPath = Path.Combine(
            TestRepository.Root,
            "Common",
            "Core",
            "PasswordManagerLocal.Common.Core.csproj");
        var project = XDocument.Load(projectPath);

        Assert.AreEqual("net10.0", Property(project, "TargetFramework"));
        Assert.IsEmpty(project.Descendants("ProjectReference").ToArray());
        Assert.IsEmpty(project.Descendants("PackageReference").ToArray());
        Assert.IsFalse(File.ReadAllText(projectPath).Contains("-windows", StringComparison.Ordinal));
    }

    [TestMethod]
    public void ProductionProjectReferenceGraphHasNoCycle()
    {
        var root = TestRepository.Root;
        var projects = TestRepository.EnumerateRepositoryFiles(root, "*.csproj")
            .ToArray();
        var graph = projects.ToDictionary(
            project => Path.GetFullPath(project),
            project => TestRepository.ReadProjectReferences(project)
                .Select(reference => TestRepository.ResolveProjectReference(project, reference))
                .Where(File.Exists)
                .ToArray(),
            StringComparer.OrdinalIgnoreCase);
        var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var trail = new Stack<string>();

        foreach (var project in graph.Keys)
            Visit(project, graph, visiting, visited, trail);
    }

    [TestMethod]
    public void AgentRemainsTheOnlyWindowsStartupRegistryWriter()
    {
        var root = TestRepository.Root;
        var callers = TestRepository.EnumerateProductionFiles(Path.Combine(root, "Windows"), "*.cs")
            .Where(path => File.ReadAllText(path).Contains(
                "new WindowsRunStartupRegistration(",
                StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(root, path))
            .ToArray();

        CollectionAssert.AreEqual(
            new[] { Path.Combine("Windows", "Agent", "Program.cs") },
            callers);
    }

    [TestMethod]
    public void ProcessTestHostIsReferencedOnlyByTheWindowsIpcTestProject()
    {
        var root = TestRepository.Root;
        var referencingProjects = TestRepository.EnumerateRepositoryFiles(root, "*.csproj")
            .Where(path => TestRepository.ReadProjectReferences(path).Any(reference =>
                reference.EndsWith(
                    "PasswordManagerLocal.Windows.Tests.Host.csproj",
                    StringComparison.OrdinalIgnoreCase)))
            .Select(path => Path.GetRelativePath(root, path))
            .ToArray();

        CollectionAssert.AreEqual(
            new[] { Path.Combine("Windows", "Tests.IPC", "PasswordManagerLocal.Windows.Tests.IPC.csproj") },
            referencingProjects);
    }

    [TestMethod]
    public void SourceFilesUseOneMatchingPrimaryType()
    {
        var root = TestRepository.Root;
        var declarationPattern = new Regex(
            @"^(?:public|internal)\s+(?:sealed\s+|abstract\s+|partial\s+|static\s+|readonly\s+)*(?:class|record(?:\s+class|\s+struct)?|struct|interface|enum)\s+(?<name>\w+)",
            RegexOptions.Multiline | RegexOptions.CultureInvariant);

        foreach (var path in TestRepository.EnumerateRepositoryFiles(root, "*.cs"))
        {
            var names = declarationPattern.Matches(File.ReadAllText(path))
                .Select(match => match.Groups["name"].Value)
                .ToArray();
            Assert.IsTrue(
                names.Length <= 1,
                $"Multiple top-level types in {Path.GetRelativePath(root, path)}: {string.Join(", ", names)}");
            if (names.Length == 0)
                continue;

            var expectedName = Path.GetFileNameWithoutExtension(path);
            if (expectedName.EndsWith(".axaml", StringComparison.Ordinal))
                expectedName = Path.GetFileNameWithoutExtension(expectedName);
            Assert.AreEqual(
                expectedName,
                names[0],
                Path.GetRelativePath(root, path));
        }
    }

    [TestMethod]
    public void MarkdownIsInDocsOrAReadmeAtASolutionOrProjectRoot()
    {
        var root = TestRepository.Root;
        var repositoryFiles = TestRepository.EnumerateRepositoryFiles(root, "*").ToArray();
        var projectRoots = repositoryFiles
            .Where(path => Path.GetExtension(path).EndsWith("proj", StringComparison.OrdinalIgnoreCase))
            .Select(path => Path.GetDirectoryName(path)!)
            .Append(Path.Combine(root, "Windows", "MicrosoftStore"))
            .Append(root)
            .ToHashSet(StringComparer.Ordinal);

        var docsPrefix = $"Docs{Path.DirectorySeparatorChar}";
        var misplaced = repositoryFiles
            .Where(path => Path.GetExtension(path).Equals(".md", StringComparison.OrdinalIgnoreCase))
            .Where(path => !Path.GetRelativePath(root, path).StartsWith(docsPrefix, StringComparison.Ordinal))
            .Where(path => Path.GetFileName(path) != "README.md" ||
                !projectRoots.Contains(Path.GetDirectoryName(path)!))
            .Select(path => Path.GetRelativePath(root, path))
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.IsEmpty(misplaced, string.Join(Environment.NewLine, misplaced));
    }

    [TestMethod]
    public void WindowsPublishEntryPointDelegatesToTheAuthoritativeProductPackager()
    {
        var root = TestRepository.Root;
        var wrapper = File.ReadAllText(Path.Combine(root, "Tools", "PublishWindowsX64.ps1"));
        var packager = File.ReadAllText(Path.Combine(root, "Tools", "Windows", "PublishWindowsProduct.ps1"));

        StringAssert.Contains(wrapper, @"Windows\PublishWindowsProduct.ps1");
        StringAssert.Contains(packager, @"Windows\Frontend\PasswordManagerLocal.Windows.Frontend.csproj");
        StringAssert.Contains(packager, @"Windows\Agent\PasswordManagerLocal.Windows.Agent.csproj");
        StringAssert.Contains(packager, @"Tools\Windows\VerifyWindowsPublishedLayout.ps1");
    }

    [TestMethod]
    public void WindowsUiProjectDefinesRepositoryRootForThePublishOptimizer()
    {
        var projectPath = Path.Combine(
            TestRepository.Root,
            "Windows",
            "Frontend",
            "PasswordManagerLocal.Windows.Frontend.csproj");
        var project = XDocument.Load(projectPath);
        var repositoryRoot = project.Descendants("RepositoryRoot").Single();
        var optimizer = project.Descendants("Exec").Single(element =>
            (element.Attribute("Command")?.Value ?? string.Empty).Contains(
                "OptimizeWindowsPublish.ps1",
                StringComparison.Ordinal));

        Assert.IsFalse(string.IsNullOrWhiteSpace(repositoryRoot.Value));
        StringAssert.Contains(optimizer.Attribute("Command")!.Value, "$(RepositoryRoot)");
        StringAssert.Contains(optimizer.Attribute("Command")!.Value, "$(WindowsPublishOptimizationPath)");
        Assert.IsFalse(optimizer.Attribute("Command")!.Value.Contains(
            "-OutputPath \"$(PublishDir)\"",
            StringComparison.Ordinal));
        StringAssert.Contains(
            project.Descendants("WindowsPublishOptimizationPath").Single().Value,
            "TrimEndingDirectorySeparator");
    }

    [TestMethod]
    public void WindowsAgentPublishOptimizerAlsoNormalizesItsOutputPath()
    {
        var project = XDocument.Load(Path.Combine(
            TestRepository.Root,
            "Windows",
            "Agent",
            "PasswordManagerLocal.Windows.Agent.csproj"));
        var optimizer = project.Descendants("Exec").Single(element =>
            (element.Attribute("Command")?.Value ?? string.Empty).Contains(
                "OptimizeWindowsPublish.ps1",
                StringComparison.Ordinal));

        StringAssert.Contains(optimizer.Attribute("Command")!.Value, "$(WindowsPublishOptimizationPath)");
        StringAssert.Contains(optimizer.Attribute("Command")!.Value, "-RemoveUnusedXmlSerializerAssembly");
        Assert.IsFalse(optimizer.Attribute("Command")!.Value.Contains(
            "-OutputPath \"$(PublishDir)\"",
            StringComparison.Ordinal));
        StringAssert.Contains(
            project.Descendants("WindowsPublishOptimizationPath").Single().Value,
            "TrimEndingDirectorySeparator");
    }

    [TestMethod]
    public void WindowsFrontendProjectProducesCanonicalExecutableNameDirectly()
    {
        var projectPath = Path.Combine(
            TestRepository.Root,
            "Windows",
            "Frontend",
            "PasswordManagerLocal.Windows.Frontend.csproj");
        var project = XDocument.Load(projectPath);

        Assert.AreEqual(
            "PasswordManagerLocal",
            project.Descendants("AssemblyName").Single().Value);
        Assert.AreEqual(
            "PasswordManagerLocal.Windows.Frontend",
            project.Descendants("RootNamespace").Single().Value);
        Assert.IsFalse(project.Descendants("WindowsFrontendExecutableName").Any());
        Assert.IsFalse(project.Descendants("WindowsFrontendExecutableFileName").Any());
        Assert.IsFalse(project.Descendants("Target").Any(target =>
            (target.Attribute("Name")?.Value ?? string.Empty).Contains(
                "RenameWindowsFrontend",
                StringComparison.Ordinal)));

        var executableNamesSource = File.ReadAllText(Path.Combine(
            TestRepository.Root,
            "Windows",
            "IPC",
            "Constants",
            "Launch",
            "WindowsExecutableNames.cs"));
        StringAssert.Contains(
            executableNamesSource,
            "UiExecutableFileName = \"PasswordManagerLocal.exe\"");
    }

    [TestMethod]
    public void WindowsPublishToolingUsesCanonicalFrontendArtifactStem()
    {
        var root = TestRepository.Root;
        var sources = new[]
        {
            File.ReadAllText(Path.Combine(root, "Tools", "Publish.ps1")),
            File.ReadAllText(Path.Combine(root, "Tools", "OptimizeWindowsPublish.ps1")),
            File.ReadAllText(Path.Combine(root, "Tools", "Windows", "VerifyWindowsPublishedLayout.ps1"))
        };

        Assert.IsTrue(sources.Any(source => source.Contains(
            "PasswordManagerLocal.exe",
            StringComparison.Ordinal)));
        Assert.IsTrue(sources.Any(source => source.Contains(
            "PasswordManagerLocal.dll",
            StringComparison.Ordinal)));
        Assert.IsTrue(sources.Any(source => source.Contains(
            "PasswordManagerLocal.deps.json",
            StringComparison.Ordinal)));
        Assert.IsTrue(sources.Any(source => source.Contains(
            "PasswordManagerLocal.runtimeconfig.json",
            StringComparison.Ordinal)));
        Assert.IsFalse(sources.Any(source => source.Contains(
            "PasswordManagerLocal.Windows.Frontend.dll",
            StringComparison.Ordinal)));
        Assert.IsFalse(sources.Any(source => source.Contains(
            "PasswordManagerLocal.Windows.Frontend.deps.json",
            StringComparison.Ordinal)));
        Assert.IsFalse(sources.Any(source => source.Contains(
            "PasswordManagerLocal.Windows.Frontend.runtimeconfig.json",
            StringComparison.Ordinal)));
    }

    [TestMethod]
    public void WindowsPublishVerifierRemainsCompatibleWithWindowsPowerShell()
    {
        var root = TestRepository.Root;
        var verifier = File.ReadAllText(Path.Combine(
            root, "Tools", "Windows", "VerifyWindowsPublishedLayout.ps1"));

        StringAssert.Contains(verifier, ".IndexOf('\\staging\\', [StringComparison]::OrdinalIgnoreCase) -ge 0");
        StringAssert.Contains(verifier, ".IndexOf('\\reports\\', [StringComparison]::OrdinalIgnoreCase) -ge 0");
        Assert.IsFalse(verifier.Contains(".Contains('\\staging\\', [StringComparison]", StringComparison.Ordinal));
        Assert.IsFalse(verifier.Contains(".Contains('\\reports\\', [StringComparison]", StringComparison.Ordinal));
        StringAssert.Contains(verifier, "[System.IO.Path]::Combine($publish, 'PasswordManagerLocal.runtimeconfig.json')");
        StringAssert.Contains(verifier, "[System.IO.Path]::Combine($publish, 'PasswordManagerLocal.Windows.Agent.runtimeconfig.json')");
        Assert.IsFalse(verifier.Contains("Join-Path $publish 'PasswordManagerLocal.runtimeconfig.json',", StringComparison.Ordinal));
    }

    [TestMethod]
    public void WindowsPublishToolingNormalizesAbsolutePathsWithoutCurrentDirectoryAssumptions()
    {
        var root = TestRepository.Root;
        var verifier = File.ReadAllText(Path.Combine(
            root, "Tools", "Windows", "VerifyWindowsPublishedLayout.ps1"));
        var packager = File.ReadAllText(Path.Combine(
            root, "Tools", "Windows", "PublishWindowsProduct.ps1"));

        StringAssert.Contains(verifier, "[System.IO.Path]::GetFullPath($PublishDirectory)");
        StringAssert.Contains(packager, "[System.IO.Path]::GetFullPath($OutputRoot)");
        Assert.IsFalse(packager.Contains("Set-Location", StringComparison.Ordinal));
        Assert.IsFalse(packager.Contains("Get-Location", StringComparison.Ordinal));
    }

    [TestMethod]
    public void WindowsProductionSourcesContainNoTestHostOrProductionTestModeReference()
    {
        var root = TestRepository.Root;
        var productionSources = TestRepository.EnumerateProductionFiles(root, "*.cs")
            .Select(File.ReadAllText)
            .ToArray();

        Assert.IsFalse(productionSources.Any(source =>
            source.Contains("PasswordManagerLocal.Windows.Tests.Host", StringComparison.Ordinal)));
        Assert.IsFalse(productionSources.Any(source =>
            source.Contains("_TEST_MODE", StringComparison.Ordinal)));
    }

    private static void Visit(
        string project,
        IReadOnlyDictionary<string, string[]> graph,
        ISet<string> visiting,
        ISet<string> visited,
        Stack<string> trail)
    {
        if (visited.Contains(project))
            return;
        if (!visiting.Add(project))
        {
            var cycle = trail.Reverse().Append(project)
                .Select(Path.GetFileName)
                .ToArray();
            Assert.Fail($"Project-reference cycle: {string.Join(" -> ", cycle)}");
        }

        trail.Push(project);
        if (graph.TryGetValue(project, out var references))
        {
            foreach (var reference in references)
                Visit(reference, graph, visiting, visited, trail);
        }
        trail.Pop();
        visiting.Remove(project);
        visited.Add(project);
    }

    private static string? Property(XDocument project, string name) =>
        project.Descendants(name).Select(element => element.Value).FirstOrDefault();
}
