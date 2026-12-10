using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace PasswordManagerLocal.Common.Tests.TestInfrastructure;

internal static class TestRepository
{
    internal static string Root { get; } = FindRoot();

    internal static string[] ReadProjectReferences(string projectPath) =>
        XDocument.Load(projectPath)
            .Descendants("ProjectReference")
            .Select(reference => (string?)reference.Attribute("Include") ?? string.Empty)
            .ToArray();

    internal static IEnumerable<string> EnumerateProductionFiles(string directory, string searchPattern) =>
        Directory.EnumerateFiles(directory, searchPattern, SearchOption.AllDirectories)
            .Where(path => !Path.GetRelativePath(directory, path)
                .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(IsExcludedPathPart));

    private static bool IsExcludedPathPart(string part) =>
        part is "bin" or "obj" or ".git" or "artifacts" or "Tests" ||
        part.StartsWith("Tests.", StringComparison.Ordinal) ||
        part.EndsWith(".Tests.csproj", StringComparison.Ordinal);

    private static string FindRoot([CallerFilePath] string sourcePath = "")
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Path.GetDirectoryName(sourcePath), Directory.GetCurrentDirectory() })
        {
            if (string.IsNullOrEmpty(start))
                continue;

            for (var directory = new DirectoryInfo(start); directory is not null; directory = directory.Parent)
            {
                if (File.Exists(Path.Combine(directory.FullName, "PasswordManagerLocal.sln")) &&
                    File.Exists(Path.Combine(directory.FullName, "Common", "Tests", "PasswordManagerLocal.Common.Tests.csproj")))
                    return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException(
            $"Could not locate PasswordManagerLocal.sln from '{AppContext.BaseDirectory}' or '{sourcePath}'.");
    }
}
