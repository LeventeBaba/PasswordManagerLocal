using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Architecture;

[TestClass]
public sealed class CommonBackendFormattingTests
{
    private static readonly string BackendRoot = Path.Combine(TestRepository.Root, "Common", "Backend");

    private static readonly CSharpParseOptions ReleaseSyntax = new(LanguageVersion.Latest, DocumentationMode.Parse);
    private static readonly CSharpParseOptions DebugSyntax = ReleaseSyntax.WithPreprocessorSymbols("DEBUG");

    [TestMethod]
    public void BackendNamespacesFollowSourceFolders()
    {
        const string rootNamespace = "PasswordManagerLocal.Common.Backend";
        var violations = new List<string>();

        foreach (var path in SourceFiles())
        {
            var relativePath = Path.GetRelativePath(BackendRoot, path);
            if (relativePath == "GlobalUsings.Contracts.cs")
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
    public void AdjacentMethodsAndConstructorsHaveTheRequiredBlankLines()
    {
        var violations = new HashSet<string>(StringComparer.Ordinal);

        foreach (var path in SourceFiles())
        {
            var relativePath = Path.GetRelativePath(BackendRoot, path);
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

    private static IEnumerable<string> SourceFiles() =>
        TestRepository.EnumerateProductionFiles(BackendRoot, "*.cs");
}
