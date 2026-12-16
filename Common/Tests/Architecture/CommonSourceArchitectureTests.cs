using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Xml.Linq;

namespace PasswordManagerLocal.Common.Tests.Architecture;

[TestClass]
public sealed class CommonSourceArchitectureTests
{
    private static readonly CSharpParseOptions ReleaseSyntax = new(LanguageVersion.Latest, DocumentationMode.Parse);
    private static readonly CSharpParseOptions DebugSyntax = ReleaseSyntax.WithPreprocessorSymbols("DEBUG");
    private static readonly CSharpParseOptions WindowsStoreSyntax = ReleaseSyntax.WithPreprocessorSymbols("PML_WINDOWS_STORE");
    private static readonly CSharpParseOptions WindowsNativeAotSyntax = ReleaseSyntax.WithPreprocessorSymbols("PML_WINDOWS_UNIFIED_NATIVE_AOT");

    private static readonly Lazy<string[]> CSharpProjects = new(() =>
        TestRepository.EnumerateRepositoryFiles(TestRepository.Root, "*.csproj").Order(StringComparer.Ordinal).ToArray());
    private static readonly Lazy<Dictionary<string, SyntaxTree[]>> SourceTrees = new(() =>
        TestRepository.EnumerateRepositoryFiles(TestRepository.Root, "*.cs")
            .Order(StringComparer.Ordinal)
            .ToDictionary(path => path, path => ParseSourceFile(path).ToArray(), StringComparer.Ordinal));

    [TestMethod]
    public void NamespacesFollowSourceFolders()
    {
        var violations = new HashSet<string>(StringComparer.Ordinal);
        // Linked sources follow their owning project's folders.
        foreach (var (path, trees) in SourceTrees.Value)
        {
            var directory = RepositoryRelativePath(Path.GetDirectoryName(path)!);
            var expected = directory == "." ? "PasswordManagerLocal" : "PasswordManagerLocal." + directory.Replace('/', '.');
            foreach (var tree in trees)
            {
                var members = tree.GetCompilationUnitRoot().Members;
                if (members.Count == 0)
                    continue;

                if (members.Count != 1 || members[0] is not BaseNamespaceDeclarationSyntax declaration ||
                    declaration.Name.ToString() != expected)
                    violations.Add($"{RepositoryRelativePath(path)}: expected namespace {expected}.");
            }
        }

        AssertNoViolations(violations);
    }


    [TestMethod]
    public void SourceFilesDeclareOneMatchingType()
    {
        var violations = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (path, trees) in SourceTrees.Value)
        {
            var relativePath = RepositoryRelativePath(path);
            if (IsDeclarationFreeSourceFile(path, trees))
                continue;

            var expected = ExpectedTypeName(path);
            var activeDeclarations = trees.Select(DeclaredTypeNames)
                .Where(types => types.Length > 0)
                .ToArray();
            if (activeDeclarations.Length == 0)
                violations.Add($"{relativePath}: expected a type declaration named {expected}.");

            foreach (var types in activeDeclarations)
            {
                if (types.Length != 1 || types[0] != expected)
                    violations.Add($"{relativePath}: expected only {expected}, found {string.Join(", ", types)}.");
            }
        }

        foreach (var project in CSharpProjects.Value)
        {
            var projectDirectory = Path.GetDirectoryName(project)!;
            var files = SourceTrees.Value.Keys
                .Where(path => path.StartsWith(projectDirectory + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                .Concat(LinkedSourceFiles(project))
                .Distinct(StringComparer.Ordinal)
                .Where(path => !SourceTrees.Value.TryGetValue(path, out var trees) || !IsDeclarationFreeSourceFile(path, trees));
            foreach (var names in files.GroupBy(ExpectedTypeName, StringComparer.Ordinal).Where(group => group.Count() > 1))
            {
                var paths = string.Join(", ", names.Select(RepositoryRelativePath));
                violations.Add($"{RepositoryRelativePath(project)}: duplicate source filename {names.Key} in {paths}.");
            }
        }

        AssertNoViolations(violations);
    }


    [TestMethod]
    public void SourceFoldersHaveAtLeastTwoProjectEntries()
    {
        var violations = new List<string>();
        foreach (var projectRoot in TestRepository.EnumerateProjectRoots())
        {
            var project = RepositoryRelativePath(projectRoot);
            var entries = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            foreach (var file in TestRepository.EnumerateRepositoryFiles(projectRoot, "*"))
            {
                var entry = file;
                for (var directory = Path.GetDirectoryName(file)!;
                     directory != projectRoot;
                     directory = Path.GetDirectoryName(directory)!)
                {
                    if (!entries.TryGetValue(directory, out var children))
                        entries.Add(directory, children = new HashSet<string>(StringComparer.Ordinal));
                    children.Add(entry);
                    entry = directory;
                }
            }

            foreach (var (directory, children) in entries)
            {
                if (children.Count >= 2 ||
                    (project == "Android/Frontend" && IsAndroidFrontendLayoutFolder(Path.GetRelativePath(projectRoot, directory))))
                    continue;

                violations.Add($"{RepositoryRelativePath(directory)}: expected at least two project entries.");
            }
        }

        AssertNoViolations(violations);
    }


    [TestMethod]
    public void AdjacentMethodsAndConstructorsHaveTheRequiredBlankLines()
    {
        var violations = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (path, trees) in SourceTrees.Value)
        {
            var relativePath = RepositoryRelativePath(path);
            foreach (var tree in trees)
                violations.UnionWith(FindSpacingViolations(tree, relativePath));
        }

        AssertNoViolations(violations);
    }


    [TestMethod]
    public void InterfacesLiveInAbstractions()
    {
        var projectRoots = CSharpProjects.Value.Select(project => Path.GetDirectoryName(project)!)
            .OrderByDescending(directory => directory.Length)
            .ToArray();
        var violations = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (path, trees) in SourceTrees.Value)
        {
            var owner = projectRoots.FirstOrDefault(directory =>
                path.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.Ordinal));
            if (owner is null)
                continue;

            var relativePath = RepositoryRelativePath(path);
            var abstractions = "Abstractions" + Path.DirectorySeparatorChar;
            var inAbstractions = Path.GetRelativePath(owner, path).StartsWith(abstractions, StringComparison.Ordinal);
            var activeTrees = trees.Where(tree => tree.GetCompilationUnitRoot().Members.Count > 0).ToArray();
            if (inAbstractions && activeTrees.Length == 0)
                violations.Add($"{relativePath}: Abstractions files must declare one interface.");

            foreach (var tree in activeTrees)
            {
                var interfaces = tree.GetRoot().DescendantNodes().OfType<InterfaceDeclarationSyntax>().ToArray();
                if (inAbstractions)
                {
                    if (interfaces.Length != 1 || DeclaredTypeNames(tree).Length != 1)
                        violations.Add($"{relativePath}: Abstractions files must declare one interface.");
                    continue;
                }

                foreach (var declaration in interfaces)
                    violations.Add($"{relativePath}: move {declaration.Identifier.ValueText} under Abstractions.");
            }
        }

        AssertNoViolations(violations);
    }


    [TestMethod]
    [DataRow("class", "public Example() { }\n\n\n\n\npublic void Run() { }", 0)]
    [DataRow("class", "public Example() { }\n\n\npublic void Run() { }", 1)]
    [DataRow("class", "public void Run() { }\n\n\npublic Example() { }", 1)]
    [DataRow("class", "public void First() { }\n\n\n/// <summary>Second.</summary>\n[Obsolete]\npublic void Second() { }", 0)]
    [DataRow("class", "public void First() { }\n\n/// <summary>Second.</summary>\n[Obsolete]\npublic void Second() { }", 1)]
    [DataRow("class", "public void First() { }\n\n\n\npublic void Second() { }", 1)]
    [DataRow("class", "public void First() { }\npublic int Value { get; set; }\npublic void Second() { }", 0)]
    [DataRow("class", "public void First() { }\n#if DEBUG\npublic void Second() { }\n#endif\n", 0)]
    [DataRow("interface", "void First();\n\n\nvoid Second();", 0)]
    [DataRow("interface", "void First();\nvoid Second();", 1)]
    public void SpacingCheckRecognizesMemberBoundaries(string typeKind, string members, int expectedViolations)
    {
        var tree = CSharpSyntaxTree.ParseText(typeKind + " Example {\n" + members + "\n}", DebugSyntax);

        Assert.HasCount(expectedViolations, FindSpacingViolations(tree, "Example.cs").ToArray());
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


    private static bool IsAndroidFrontendLayoutFolder(string relativePath) =>
        relativePath is "Properties" or "Resources" ||
        relativePath.StartsWith("Resources" + Path.DirectorySeparatorChar, StringComparison.Ordinal);


    private static bool IsDeclarationFreeSourceFile(string path, IEnumerable<SyntaxTree> trees)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        var isImportOrAssemblyFile = name is "AssemblyInfo" or "GlobalUsings" ||
            name.StartsWith("GlobalUsings.", StringComparison.Ordinal) ||
            name.EndsWith(".GlobalUsings", StringComparison.Ordinal);
        return isImportOrAssemblyFile && trees.All(tree => tree.GetCompilationUnitRoot().Members.Count == 0);
    }


    private static string ExpectedTypeName(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        return name.EndsWith(".axaml", StringComparison.Ordinal) ? Path.GetFileNameWithoutExtension(name) : name;
    }


    private static string RepositoryRelativePath(string path) =>
        Path.GetRelativePath(TestRepository.Root, path).Replace(Path.DirectorySeparatorChar, '/');


    private static IEnumerable<string> LinkedSourceFiles(string projectPath) =>
        XDocument.Load(projectPath).Descendants("Compile")
            .Where(item => item.Attribute("Link") is not null || item.Element("Link") is not null)
            .Select(item => (string?)item.Attribute("Include"))
            .OfType<string>()
            .Select(path => TestRepository.ResolveProjectReference(projectPath, path));


    private static void AssertNoViolations(IEnumerable<string> violations)
    {
        var ordered = violations.Order(StringComparer.Ordinal).ToArray();
        Assert.IsEmpty(ordered, string.Join(Environment.NewLine, ordered));
    }
}
