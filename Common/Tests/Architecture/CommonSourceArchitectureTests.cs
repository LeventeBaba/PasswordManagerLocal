using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace PasswordManagerLocal.Common.Tests.Architecture;

[TestClass]
public sealed class CommonSourceArchitectureTests
{
    private static readonly CSharpParseOptions ReleaseSyntax = new(LanguageVersion.Latest, DocumentationMode.Parse);
    private static readonly CSharpParseOptions DebugSyntax = ReleaseSyntax.WithPreprocessorSymbols("DEBUG");
    private static readonly CSharpParseOptions WindowsStoreSyntax = ReleaseSyntax.WithPreprocessorSymbols("PML_WINDOWS_STORE");
    private static readonly CSharpParseOptions WindowsNativeAotSyntax = ReleaseSyntax.WithPreprocessorSymbols("PML_WINDOWS_UNIFIED_NATIVE_AOT");
    // These markers catch common cases. Code review covers the rest of the English requirement.
    private static readonly Regex NonEnglishCommentMarkers = new(
        @"\b(?:hogy|illetve|nincs|ennél|ebben|ezért|mivel|függvény|metódus|jelszó|indítás|beállítás)\b|[\u0400-\u052f\u3040-\u30ff\u3400-\u9fff]{2,}",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    [TestMethod]
    [DataRow("Android/Backend")]
    [DataRow("Android/Frontend")]
    [DataRow("Android/Runtime")]
    [DataRow("Common/Backend")]
    [DataRow("Common/Core")]
    [DataRow("Common/Frontend")]
    [DataRow("Common/Profiling")]
    [DataRow("Common/Tests")]
    [DataRow("Windows/Agent")]
    [DataRow("Windows/EndpointRpc/Client")]
    [DataRow("Windows/EndpointRpc/Contracts")]
    [DataRow("Windows/EndpointRpc/Server")]
    [DataRow("Windows/Frontend")]
    [DataRow("Windows/IPC")]
    [DataRow("Windows/Packaging")]
    [DataRow("Windows/Tests")]
    [DataRow("Windows/Tests.Host")]
    public void NamespacesFollowSourceFolders(string project)
    {
        var projectRoot = ProjectRoot(project);
        var rootNamespace = "PasswordManagerLocal." + project.Replace('/', '.');
        var violations = new HashSet<string>(StringComparer.Ordinal);

        // Linked sources follow their owning project's folders.
        foreach (var path in TestRepository.EnumerateRepositoryFiles(projectRoot, "*.cs"))
        {
            var relativePath = Path.GetRelativePath(projectRoot, path);
            var relativeDirectory = Path.GetDirectoryName(relativePath);
            var expected = string.IsNullOrEmpty(relativeDirectory)
                ? rootNamespace
                : rootNamespace + "." + relativeDirectory.Replace(Path.DirectorySeparatorChar, '.');

            foreach (var tree in ParseSourceFile(path))
            {
                var members = tree.GetCompilationUnitRoot().Members;
                if (members.Count == 0)
                    continue;

                if (members.Count != 1 || members[0] is not BaseNamespaceDeclarationSyntax declaration ||
                    declaration.Name.ToString() != expected)
                    violations.Add($"{relativePath}: expected namespace {expected}.");
            }
        }

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations.Order(StringComparer.Ordinal)));
    }

    [TestMethod]
    [DataRow("Common/Backend")]
    [DataRow("Common/Core")]
    [DataRow("Android/Backend")]
    [DataRow("Android/Frontend")]
    [DataRow("Android/Runtime")]
    [DataRow("Common/Profiling")]
    [DataRow("Common/Frontend")]
    [DataRow("Windows/IPC")]
    [DataRow("Windows/Agent")]
    [DataRow("Windows/Frontend")]
    [DataRow("Windows/EndpointRpc/Client")]
    [DataRow("Windows/EndpointRpc/Contracts")]
    [DataRow("Windows/Packaging")]
    [DataRow("Windows/Installer")]
    [DataRow("Windows/MicrosoftStore")]
    [DataRow("Windows/Tests")]
    [DataRow("Windows/Tests.Host")]
    public void SourceFilesDeclareOneMatchingType(string project)
    {
        var projectRoot = ProjectRoot(project);
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var path in SourceFiles(projectRoot, project))
        {
            var relativePath = Path.GetRelativePath(projectRoot, path);
            var expected = Path.GetFileNameWithoutExtension(path);
            var declarationFree = IsDeclarationFreeSourceFile(project, relativePath);
            var declarations = ParseSourceFile(path).Select(DeclaredTypeNames);
            if (declarationFree)
            {
                Assert.IsEmpty(declarations.SelectMany(types => types), relativePath);
                continue;
            }

            Assert.IsTrue(names.Add(expected), $"Duplicate source filename {relativePath}.");
            // A platform-specific source file can be inactive in other build configurations.
            var activeDeclarations = declarations.Where(types => types.Length > 0).ToArray();
            Assert.IsNotEmpty(activeDeclarations, $"{relativePath}: expected a type declaration.");
            foreach (var types in activeDeclarations)
            {
                Assert.HasCount(1, types, $"{relativePath}: {string.Join(", ", types)}");
                Assert.AreEqual(expected, types[0], relativePath);
            }
        }
    }

    [TestMethod]
    [DataRow("Common/Backend")]
    [DataRow("Common/Core")]
    [DataRow("Android/Backend")]
    [DataRow("Android/Frontend")]
    [DataRow("Android/Runtime")]
    [DataRow("Common/Tests")]
    [DataRow("Common/Frontend")]
    [DataRow("Windows/IPC")]
    [DataRow("Windows/Agent")]
    [DataRow("Windows/Frontend")]
    [DataRow("Windows/EndpointRpc/Client")]
    [DataRow("Windows/EndpointRpc/Contracts")]
    [DataRow("Windows/Packaging")]
    [DataRow("Windows/Installer")]
    [DataRow("Windows/MicrosoftStore")]
    [DataRow("Windows/Tests")]
    [DataRow("Windows/Tests.Host")]
    public void SourceFoldersHaveAtLeastTwoProjectFiles(string project)
    {
        var projectRoot = ProjectRoot(project);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var isWindowsTestProject = IsWindowsTestProject(project);
        var countDirectEntries = isWindowsTestProject ||
            project is "Windows/Agent" or "Windows/Frontend" or "Windows/EndpointRpc/Client" or "Windows/EndpointRpc/Contracts";
        var isTestProject = isWindowsTestProject || project == "Common/Tests";
        var countedEntries = new HashSet<string>(StringComparer.Ordinal);
        var includeAllProjectAssets = isTestProject || countDirectEntries ||
            project is "Common/Frontend" or "Windows/IPC" or "Windows/Packaging" or "Windows/Installer" or "Windows/MicrosoftStore" ||
            project.StartsWith("Android/", StringComparison.Ordinal);
        var files = isTestProject
            ? TestRepository.EnumerateRepositoryFiles(projectRoot, "*")
            : TestRepository.EnumerateProductionFiles(projectRoot, "*");
        var assets = files.Where(path => includeAllProjectAssets || Path.GetExtension(path) is ".cs" or ".sql" or ".proto");

        foreach (var path in assets)
        {
            var entry = path;
            for (var directory = Path.GetDirectoryName(path)!;
                 directory != projectRoot;
                 directory = Path.GetDirectoryName(directory)!)
            {
                if (!countDirectEntries || countedEntries.Add(entry))
                    counts[directory] = counts.GetValueOrDefault(directory) + 1;
                entry = directory;
            }
        }

        var violations = counts
            .Where(folder => folder.Value < 2)
            .Select(folder => Path.GetRelativePath(projectRoot, folder.Key))
            .Where(path => project != "Android/Frontend" || !IsAndroidFrontendLayoutFolder(path))
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    [DataRow("Common/Backend")]
    [DataRow("Common/Core")]
    [DataRow("Android/Backend")]
    [DataRow("Android/Frontend")]
    [DataRow("Android/Runtime")]
    [DataRow("Common/Profiling")]
    [DataRow("Common/Frontend")]
    [DataRow("Windows/IPC")]
    [DataRow("Windows/Agent")]
    [DataRow("Windows/Frontend")]
    [DataRow("Windows/EndpointRpc/Client")]
    [DataRow("Windows/EndpointRpc/Contracts")]
    [DataRow("Windows/Packaging")]
    [DataRow("Windows/Installer")]
    [DataRow("Windows/MicrosoftStore")]
    [DataRow("Windows/Tests")]
    [DataRow("Windows/Tests.Host")]
    public void AdjacentMethodsAndConstructorsHaveTheRequiredBlankLines(string project)
    {
        var projectRoot = ProjectRoot(project);
        var violations = new HashSet<string>(StringComparer.Ordinal);

        foreach (var path in SourceFiles(projectRoot, project))
        {
            var relativePath = Path.GetRelativePath(projectRoot, path);
            foreach (var tree in ParseSourceFile(path))
                violations.UnionWith(FindSpacingViolations(tree, relativePath));
        }

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations.Order(StringComparer.Ordinal)));
    }

    [TestMethod]
    [DataRow("Android/Backend")]
    [DataRow("Android/Frontend")]
    [DataRow("Android/Runtime")]
    [DataRow("Common/Frontend")]
    [DataRow("Windows/Frontend")]
    [DataRow("Windows/EndpointRpc/Client")]
    [DataRow("Windows/EndpointRpc/Contracts")]
    public void InterfacesLiveInAbstractions(string project)
    {
        var projectRoot = ProjectRoot(project);
        var abstractions = "Abstractions" + Path.DirectorySeparatorChar;
        var violations = new HashSet<string>(StringComparer.Ordinal);

        foreach (var path in SourceFiles(projectRoot, project))
        {
            var relativePath = Path.GetRelativePath(projectRoot, path);
            var inAbstractions = relativePath.StartsWith(abstractions, StringComparison.Ordinal);
            foreach (var tree in ParseSourceFile(path))
            {
                var interfaces = tree.GetRoot().DescendantNodes().OfType<InterfaceDeclarationSyntax>().ToArray();
                if (inAbstractions)
                {
                    if ((project is "Common/Frontend" or "Windows/Frontend" or "Windows/EndpointRpc/Client" or "Windows/EndpointRpc/Contracts") &&
                        (interfaces.Length != 1 || DeclaredTypeNames(tree).Length != 1))
                        violations.Add($"{relativePath}: Abstractions files must declare one interface.");
                    continue;
                }

                foreach (var declaration in interfaces)
                    violations.Add($"{relativePath}: move {declaration.Identifier.ValueText} under Abstractions.");
            }
        }

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations.Order(StringComparer.Ordinal)));
    }

    [TestMethod]
    [DataRow("Android/Backend")]
    [DataRow("Android/Frontend")]
    [DataRow("Android/Runtime")]
    [DataRow("Common/Frontend")]
    [DataRow("Windows/EndpointRpc/Contracts")]
    public void CommentsAvoidRecognizableNonEnglishProse(string project)
    {
        var projectRoot = ProjectRoot(project);
        var violations = new HashSet<string>(StringComparer.Ordinal);

        foreach (var path in SourceFiles(projectRoot, project))
        {
            var relativePath = Path.GetRelativePath(projectRoot, path);
            foreach (var tree in ParseSourceFile(path))
            {
                foreach (var trivia in tree.GetRoot().DescendantTrivia().Where(IsComment))
                {
                    if (NonEnglishCommentMarkers.IsMatch(trivia.ToString()))
                    {
                        var line = tree.GetLineSpan(trivia.Span).StartLinePosition.Line + 1;
                        violations.Add($"{relativePath}:{line}: write the comment in English.");
                    }
                }
            }
        }

        var xmlFiles = TestRepository.EnumerateProductionFiles(projectRoot, "*")
            .Where(path => Path.GetExtension(path) is ".xml" or ".axaml" or ".csproj");
        foreach (var path in xmlFiles)
        {
            var relativePath = Path.GetRelativePath(projectRoot, path);
            var comments = XDocument.Load(path, LoadOptions.SetLineInfo).DescendantNodes().OfType<XComment>();
            foreach (var comment in comments)
            {
                if (NonEnglishCommentMarkers.IsMatch(comment.Value))
                    violations.Add($"{relativePath}:{((IXmlLineInfo)comment).LineNumber}: write the comment in English.");
            }
        }

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations.Order(StringComparer.Ordinal)));
    }

    [TestMethod]
    [DataRow("Requests", "Request")]
    [DataRow("Responses", "Response")]
    public void EndpointRpcPayloadFilesUseTheirExpectedFolderAndSuffix(string folder, string suffix)
    {
        var projectRoot = ProjectRoot("Windows/EndpointRpc/Contracts");
        var folderPrefix = folder + Path.DirectorySeparatorChar;
        var violations = TestRepository.EnumerateProductionFiles(projectRoot, "*")
            .Select(path => Path.GetRelativePath(projectRoot, path))
            .Where(path => path.StartsWith(folderPrefix, StringComparison.Ordinal) !=
                Path.GetFileNameWithoutExtension(path).EndsWith(suffix, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    [DataRow("public Example() { }\n\n\n\n\npublic void Run() { }", 0)]
    [DataRow("public Example() { }\n\n\npublic void Run() { }", 1)]
    [DataRow("public void Run() { }\n\n\npublic Example() { }", 1)]
    [DataRow("public void First() { }\n\n\n/// <summary>Second.</summary>\n[Obsolete]\npublic void Second() { }", 0)]
    [DataRow("public void First() { }\n\n/// <summary>Second.</summary>\n[Obsolete]\npublic void Second() { }", 1)]
    [DataRow("public void First() { }\n\n\n\npublic void Second() { }", 1)]
    [DataRow("public void First() { }\npublic int Value { get; set; }\npublic void Second() { }", 0)]
    [DataRow("public void First() { }\n#if DEBUG\npublic void Second() { }\n#endif\n", 0)]
    public void SpacingCheckRecognizesMemberBoundaries(string members, int expectedViolations)
    {
        var tree = CSharpSyntaxTree.ParseText("class Example {\n" + members + "\n}", DebugSyntax);

        Assert.HasCount(expectedViolations, FindSpacingViolations(tree, "Example.cs").ToArray());
    }

    [TestMethod]
    [DataRow("void First();\n\n\nvoid Second();", 0)]
    [DataRow("void First();\nvoid Second();", 1)]
    public void SpacingCheckRecognizesInterfaceMethods(string members, int expectedViolations)
    {
        var tree = CSharpSyntaxTree.ParseText("interface IExample {\n" + members + "\n}", ReleaseSyntax);

        Assert.HasCount(expectedViolations, FindSpacingViolations(tree, "IExample.cs").ToArray());
    }

    private static string[] DeclaredTypeNames(SyntaxTree tree) => tree.GetRoot()
        .DescendantNodes()
        .Select(node => node switch
        {
            BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
            DelegateDeclarationSyntax type => type.Identifier.ValueText,
            _ => null
        })
        .OfType<string>()
        .ToArray();

    private static IEnumerable<string> FindSpacingViolations(SyntaxTree tree, string path)
    {
        var lines = tree.GetText().Lines;
        foreach (var type in tree.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>())
        {
            for (var index = 1; index < type.Members.Count; index++)
            {
                var previous = type.Members[index - 1];
                var next = type.Members[index];
                var expected = (previous, next) switch
                {
                    (MethodDeclarationSyntax, MethodDeclarationSyntax) => 2,
                    (ConstructorDeclarationSyntax, MethodDeclarationSyntax) => 4,
                    (MethodDeclarationSyntax, ConstructorDeclarationSyntax) => 4,
                    _ => 0
                };
                if (expected == 0)
                    continue;

                var leading = next.GetLeadingTrivia();
                if (leading.Any(trivia => trivia.IsDirective || trivia.IsKind(SyntaxKind.DisabledTextTrivia)))
                    continue;

                var lineBefore = lines.GetLineFromPosition(previous.Span.End - 1).LineNumber;
                var declarationLine = lines.GetLineFromPosition(next.SpanStart).LineNumber;
                var firstLine = declarationLine;
                foreach (var trivia in leading)
                {
                    if (trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) ||
                        trivia.IsKind(SyntaxKind.MultiLineCommentTrivia) ||
                        trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia) ||
                        trivia.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia))
                    {
                        firstLine = lines.GetLineFromPosition(trivia.SpanStart).LineNumber;
                        break;
                    }
                }

                var blankLines = 0;
                for (var line = lineBefore + 1; line < firstLine; line++)
                {
                    if (string.IsNullOrWhiteSpace(lines[line].ToString()))
                        blankLines++;
                }

                if (blankLines != expected)
                    yield return $"{path}:{declarationLine + 1} expected {expected} blank lines, found {blankLines}.";
            }
        }
    }

    private static IEnumerable<SyntaxTree> ParseSourceFile(string path)
    {
        var source = File.ReadAllText(path);
        var releaseTree = CSharpSyntaxTree.ParseText(source, ReleaseSyntax);
        yield return releaseTree;
        if (releaseTree.GetRoot().ContainsDirectives)
        {
            yield return CSharpSyntaxTree.ParseText(source, DebugSyntax);
            if (source.Contains("PML_WINDOWS_STORE", StringComparison.Ordinal))
                yield return CSharpSyntaxTree.ParseText(source, WindowsStoreSyntax);
            if (source.Contains("PML_WINDOWS_UNIFIED_NATIVE_AOT", StringComparison.Ordinal))
                yield return CSharpSyntaxTree.ParseText(source, WindowsNativeAotSyntax);
        }
    }

    private static bool IsComment(SyntaxTrivia trivia) => trivia.Kind() is
        SyntaxKind.SingleLineCommentTrivia or SyntaxKind.MultiLineCommentTrivia or
        SyntaxKind.SingleLineDocumentationCommentTrivia or SyntaxKind.MultiLineDocumentationCommentTrivia;

    private static bool IsAndroidFrontendLayoutFolder(string relativePath) =>
        relativePath is "Properties" or "Resources" ||
        relativePath.StartsWith("Resources" + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    private static string ProjectRoot(string project) =>
        Path.Combine(TestRepository.Root, project.Replace('/', Path.DirectorySeparatorChar));

    private static bool IsDeclarationFreeSourceFile(string project, string relativePath) => relativePath switch
    {
        "GlobalUsings.Contracts.cs" => project is "Common/Backend" or "Common/Frontend" or "Windows/Agent" or "Windows/Frontend" or "Windows/EndpointRpc/Client" or "Windows/EndpointRpc/Contracts" or "Windows/Tests" ||
            project.StartsWith("Android/", StringComparison.Ordinal),
        "AssemblyInfo.cs" => project == "Android/Runtime",
        "IpcOrganization.GlobalUsings.cs" => project is "Windows/IPC" or "Windows/Agent" or "Windows/Frontend" or "Windows/EndpointRpc/Client" or "Windows/Tests.Host",
        "GlobalUsings.Ipc.cs" => project == "Windows/Tests",
        _ => false
    };

    private static bool IsWindowsTestProject(string project) => project is "Windows/Tests" or "Windows/Tests.Host";

    private static IEnumerable<string> SourceFiles(string projectRoot, string project)
    {
        if (!IsWindowsTestProject(project))
            return TestRepository.EnumerateProductionFiles(projectRoot, "*.cs");

        var projectPath = Directory.EnumerateFiles(projectRoot, "*.csproj").Single();
        var linkedSources = XDocument.Load(projectPath).Descendants("Compile")
            .Where(item => item.Attribute("Link") is not null)
            .Select(item => (string?)item.Attribute("Include"))
            .OfType<string>()
            .Select(path => Path.GetFullPath(Path.Combine(projectRoot, path.Replace('\\', Path.DirectorySeparatorChar))));
        return TestRepository.EnumerateRepositoryFiles(projectRoot, "*.cs").Concat(linkedSources);
    }
}
