using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Architecture;

[TestClass]
public sealed class CommonBackendLayoutTests
{
    private static readonly string BackendRoot = Path.Combine(TestRepository.Root, "Common", "Backend");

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

    private static string[] SourceFiles() =>
        TestRepository.EnumerateProductionFiles(BackendRoot, "*.cs").ToArray();

    private static string TypeName(Type type) => type.Name.Split('`')[0];
}
