using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Architecture;

[TestClass]
public sealed class CommonSourceArchitectureTests
{
    private static readonly CSharpParseOptions ReleaseSyntax = new(LanguageVersion.Latest, DocumentationMode.Parse);
    private static readonly CSharpParseOptions DebugSyntax = ReleaseSyntax.WithPreprocessorSymbols("DEBUG");

    [TestMethod]
    [DataRow("Backend")]
    [DataRow("Contracts")]
    public void NamespacesFollowSourceFolders(string project)
    {
        var projectRoot = ProjectRoot(project);
        var rootNamespace = $"PasswordManagerLocal.Common.{project}";
        var violations = new List<string>();

        foreach (var path in SourceFiles(projectRoot))
        {
            var relativePath = Path.GetRelativePath(projectRoot, path);
            if (IsGlobalUsingsFile(project, relativePath))
                continue;

            var relativeDirectory = Path.GetDirectoryName(relativePath);
            var expected = string.IsNullOrEmpty(relativeDirectory)
                ? rootNamespace
                : rootNamespace + "." + relativeDirectory.Replace(Path.DirectorySeparatorChar, '.');

            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(path), ReleaseSyntax).GetCompilationUnitRoot();
            var namespaces = root.Members.OfType<BaseNamespaceDeclarationSyntax>().ToArray();
            if (namespaces.Length != 1 || namespaces[0].Name.ToString() != expected)
                violations.Add($"{relativePath}: expected namespace {expected}.");
        }

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    [DataRow("Backend")]
    [DataRow("Contracts")]
    public void SourceFilesDeclareOneMatchingType(string project)
    {
        var projectRoot = ProjectRoot(project);
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var path in SourceFiles(projectRoot))
        {
            var relativePath = Path.GetRelativePath(projectRoot, path);
            var expected = Path.GetFileNameWithoutExtension(path);
            var source = File.ReadAllText(path);
            var release = CSharpSyntaxTree.ParseText(source, ReleaseSyntax);

            if (IsGlobalUsingsFile(project, relativePath))
            {
                Assert.IsEmpty(DeclaredTypeNames(release), relativePath);
                continue;
            }

            Assert.IsTrue(names.Add(expected), $"Duplicate source filename {relativePath}.");
            AssertMatchingType(release, expected, relativePath);
            if (release.GetRoot().ContainsDirectives)
                AssertMatchingType(CSharpSyntaxTree.ParseText(source, DebugSyntax), expected, relativePath);
        }
    }

    [TestMethod]
    [DataRow("Backend")]
    [DataRow("Contracts")]
    public void SourceFoldersHaveAtLeastTwoProjectFiles(string project)
    {
        var projectRoot = ProjectRoot(project);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var assets = TestRepository.EnumerateProductionFiles(projectRoot, "*")
            .Where(path => Path.GetExtension(path) is ".cs" or ".sql" or ".proto");

        foreach (var path in assets)
        {
            for (var directory = Path.GetDirectoryName(path)!;
                 directory != projectRoot;
                 directory = Path.GetDirectoryName(directory)!)
            {
                counts[directory] = counts.GetValueOrDefault(directory) + 1;
            }
        }

        var violations = counts
            .Where(folder => folder.Value < 2)
            .Select(folder => Path.GetRelativePath(projectRoot, folder.Key))
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    [DataRow("Backend")]
    [DataRow("Contracts")]
    public void AdjacentMethodsAndConstructorsHaveTheRequiredBlankLines(string project)
    {
        var projectRoot = ProjectRoot(project);
        var violations = new HashSet<string>(StringComparer.Ordinal);

        foreach (var path in SourceFiles(projectRoot))
        {
            var relativePath = Path.GetRelativePath(projectRoot, path);
            var source = File.ReadAllText(path);
            var releaseTree = CSharpSyntaxTree.ParseText(source, ReleaseSyntax);
            foreach (var violation in FindSpacingViolations(releaseTree, relativePath))
                violations.Add(violation);

            if (!releaseTree.GetRoot().ContainsDirectives)
                continue;

            var debugTree = CSharpSyntaxTree.ParseText(source, DebugSyntax);
            foreach (var violation in FindSpacingViolations(debugTree, relativePath))
                violations.Add(violation);
        }

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations.Order(StringComparer.Ordinal)));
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

    private static void AssertMatchingType(SyntaxTree tree, string expected, string path)
    {
        var declarations = DeclaredTypeNames(tree);
        Assert.HasCount(1, declarations, $"{path}: {string.Join(", ", declarations)}");
        Assert.AreEqual(expected, declarations[0], path);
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

    private static string ProjectRoot(string project) => Path.Combine(TestRepository.Root, "Common", project);

    private static bool IsGlobalUsingsFile(string project, string relativePath) =>
        project == "Backend" && relativePath == "GlobalUsings.Contracts.cs";

    private static IEnumerable<string> SourceFiles(string projectRoot) =>
        TestRepository.EnumerateProductionFiles(projectRoot, "*.cs");
}
