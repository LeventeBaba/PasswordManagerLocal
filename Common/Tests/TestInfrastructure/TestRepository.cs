using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace PasswordManagerLocal.Common.Tests.TestInfrastructure;

internal static class TestRepository
{
    internal static string Root { get; } = FindRoot();

    internal static string[] ReadProjectReferences(string projectPath) =>
        XDocument.Load(projectPath)
            .Descendants("ProjectReference")
            .Select(reference => (string?)reference.Attribute("Include"))
            .OfType<string>()
            .ToArray();


    internal static string ResolveProjectReference(string projectPath, string reference) =>
        Path.GetFullPath(Path.Combine(
            Path.GetDirectoryName(projectPath)!,
            reference.Replace('\\', Path.DirectorySeparatorChar)));


    internal static IEnumerable<string> EnumerateProjectRoots() =>
        EnumerateRepositoryFiles(Root, "*.*proj")
            .Where(path => Path.GetExtension(path).EndsWith("proj", StringComparison.OrdinalIgnoreCase))
            .Select(path => Path.GetDirectoryName(path)!)
            .Append(Path.Combine(Root, "Windows", "MicrosoftStore"))
            .Where(Directory.Exists)
            .Distinct(StringComparer.Ordinal);


    internal static IEnumerable<string> EnumerateRepositoryFiles(string directory, string searchPattern) =>
        Directory.EnumerateFiles(directory, searchPattern, SearchOption.AllDirectories)
            .Where(path => !RelativePathParts(directory, path).Any(IsGeneratedPathPart));


    internal static IEnumerable<string> EnumerateProductionFiles(string directory, string searchPattern) =>
        EnumerateRepositoryFiles(directory, searchPattern)
            .Where(path => !RelativePathParts(directory, path).Any(IsTestPathPart));


    private static string[] RelativePathParts(string directory, string path) =>
        Path.GetRelativePath(directory, path).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);


    private static bool IsGeneratedPathPart(string part) =>
        part.ToLowerInvariant() is "bin" or "obj" or ".git" or ".nuget" or ".vs" or "artifacts" or "testresults";


    private static bool IsTestPathPart(string part) =>
        part == "Tests" ||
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
