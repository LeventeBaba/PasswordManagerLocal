using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PasswordManagerLocal.Common.Tests.Architecture;

[TestClass]
public sealed class BackendHostingArchitectureTests
{
    [TestMethod]
    public void BackendServicesAndStorageAreIndependentOfRuntimeHosting()
    {
        var backendRoot = Path.Combine(TestRepository.Root, "Common", "Backend");
        var folders = new[] { "Services", "Repositories", "Persistence" };
        var violations = folders
            .SelectMany(folder => Directory.EnumerateFiles(
                Path.Combine(backendRoot, folder), "*.cs", SearchOption.AllDirectories))
            .Append(Path.Combine(backendRoot, "BackendServiceCollectionExtensions.cs"))
            .Where(path =>
            {
                var source = File.ReadAllText(path);
                return source.Contains("PasswordManagerLocal.Common.Backend.Hosting", StringComparison.Ordinal) ||
                       source.Contains("PasswordManagerLocal.Common.Backend.Abstractions.Hosting", StringComparison.Ordinal);
            })
            .Select(path => Path.GetRelativePath(backendRoot, path))
            .ToArray();

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }
}
