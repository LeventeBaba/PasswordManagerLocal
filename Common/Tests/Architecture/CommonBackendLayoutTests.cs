using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Architecture;

[TestClass]
public sealed class CommonBackendLayoutTests
{
    private static readonly string BackendRoot = Path.Combine(TestRepository.Root, "Common", "Backend");

    private static readonly Regex PrimaryDeclaration = new(
        @"^(?:public|internal|file)\s+(?:(?:sealed|abstract|partial|static|readonly|ref|unsafe)\s+)*(?:(?:class|struct|interface|enum|record(?:\s+(?:class|struct))?)\s+|delegate\s+[^\r\n(]+?\s+)(?<name>\w+)",
        RegexOptions.Multiline | RegexOptions.CultureInvariant);

    [TestMethod]
    public void BackendSourceFilesHaveOneMatchingTypeAtTheTopLevel()
    {
        var files = SourceFiles();
        var typesByName = typeof(Endpoints).Assembly.GetTypes()
            .Where(type => !type.IsNested)
            .ToLookup(TypeName, StringComparer.Ordinal);
        var sourceNames = new HashSet<string>(StringComparer.Ordinal);

        foreach (var path in files)
        {
            var relativePath = Path.GetRelativePath(BackendRoot, path);
            var expectedName = Path.GetFileNameWithoutExtension(path);
            var declarations = PrimaryDeclaration.Matches(File.ReadAllText(path));
            if (relativePath == "GlobalUsings.Contracts.cs")
            {
                Assert.HasCount(0, declarations, relativePath);
                continue;
            }

            Assert.HasCount(1, declarations, relativePath);
            Assert.AreEqual(expectedName, declarations[0].Groups["name"].Value, relativePath);
            Assert.IsTrue(sourceNames.Add(expectedName), relativePath);
            var type = typesByName[expectedName].Single();
            var nested = type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic)
                .Where(nestedType => !nestedType.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
                .Select(nestedType => nestedType.Name)
                .ToArray();
            Assert.IsEmpty(nested, $"{relativePath}: {string.Join(", ", nested)}");
        }
    }

    [TestMethod]
    public void BackendFoldersContainTheirIntendedKindsOfTypes()
    {
        var typesByName = typeof(Endpoints).Assembly.GetTypes()
            .Where(type => !type.IsNested)
            .ToLookup(TypeName, StringComparer.Ordinal);
        var violations = new List<string>();
        foreach (var path in SourceFiles().Where(path => Path.GetFileName(path) != "GlobalUsings.Contracts.cs"))
        {
            var relativePath = Path.GetRelativePath(BackendRoot, path);
            var parts = relativePath.Split(Path.DirectorySeparatorChar);
            var name = Path.GetFileNameWithoutExtension(path);
            var type = typesByName[name].Single();
            var folder = parts[0];

            if (type.IsInterface != (folder == "Abstractions"))
                violations.Add($"{relativePath}: only interfaces belong in Abstractions.");

            if (folder == "Utils" && !(type.IsClass && type.IsAbstract && type.IsSealed))
                violations.Add($"{relativePath}: Utils requires a static class.");

            if (folder is "Services" or "Repositories")
            {
                var suffix = folder == "Services" ? "Service" : "Repository";
                if (!name.EndsWith(suffix, StringComparison.Ordinal))
                    violations.Add($"{relativePath}: filename must end in {suffix}.");

                var staticMethods = type.GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Static |
                        BindingFlags.Public | BindingFlags.NonPublic)
                    .Where(method => !method.IsSpecialName &&
                        !method.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
                    .Select(method => method.Name)
                    .ToArray();
                if (staticMethods.Length != 0)
                    violations.Add($"{relativePath}: static methods {string.Join(", ", staticMethods)}.");
            }

            var isHosted = !type.IsInterface && (typeof(IBackendHostedService).IsAssignableFrom(type) ||
                typeof(IInteractiveBackendHostedService).IsAssignableFrom(type) ||
                typeof(IPassiveSyncRuntime).IsAssignableFrom(type));
            var isInHostedFolder = folder == "Services" && parts.Length > 2 && parts[1] == "Hosted";
            if (isHosted != isInHostedFolder)
                violations.Add($"{relativePath}: hosted lifecycle and folder placement differ.");
        }

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void BackendSourceFoldersHaveAtLeastTwoProjectFiles()
    {
        var violations = SourceFiles()
            .Select(path => Path.GetDirectoryName(path)!)
            .Distinct(StringComparer.Ordinal)
            .Where(directory => directory != BackendRoot)
            .Where(directory => TestRepository.EnumerateProductionFiles(directory, "*").Count(path =>
                Path.GetExtension(path) is ".cs" or ".sql" or ".proto") < 2)
            .Select(directory => Path.GetRelativePath(BackendRoot, directory))
            .ToArray();

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }

    private static string[] SourceFiles() =>
        TestRepository.EnumerateProductionFiles(BackendRoot, "*.cs").ToArray();

    private static string TypeName(Type type) => type.Name.Split('`')[0];
}
