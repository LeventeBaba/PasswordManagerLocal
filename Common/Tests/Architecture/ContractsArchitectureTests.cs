using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Models.Notifications;
using PasswordManagerLocal.Common.Core.Requests.Accounts;
using PasswordManagerLocal.Common.Core.Requests.Authentication;
using PasswordManagerLocal.Common.Core.Abstractions.BackgroundSync;
using PasswordManagerLocal.Common.Core.Abstractions.Endpoints;
using PasswordManagerLocal.Common.Core.Abstractions.Notifications;
using PasswordManagerLocal.Common.Core.Abstractions.Preferences;
using PasswordManagerLocal.Common.Core.Abstractions.Runtime;
using PasswordManagerLocal.Common.Core;
using PasswordManagerLocal.Common.Core.Preferences;
using System.Reflection;
using System.Text.Json;

namespace PasswordManagerLocal.Common.Tests.Architecture;

[TestClass]
public sealed class ContractsArchitectureTests
{
    [TestMethod]
    public void CoreAssemblyHasNoForbiddenImplementationReferences()
    {
        var forbiddenPrefixes = new[]
        {
            "Avalonia", "ReactiveUI",
            "PasswordManagerLocal.Common.Backend", "PasswordManagerLocal.Windows",
            "Mono.Android", "System.Windows.Forms"
        };

        var references = typeof(IEndpoints).Assembly.GetReferencedAssemblies().Select(reference => reference.Name ?? string.Empty).ToArray();
        foreach (var forbiddenPrefix in forbiddenPrefixes)
            Assert.IsFalse(references.Any(reference => reference.StartsWith(forbiddenPrefix, StringComparison.Ordinal)),
                $"Core references forbidden assembly prefix '{forbiddenPrefix}'.");
    }


    [TestMethod]
    public void ContractFilesMatchTheirTopLevelFolders()
    {
        var root = Path.Combine(TestRepository.Root, "Common", "Core");
        var foldersByType = typeof(IEndpoints).Assembly.GetTypes()
            .Where(type => !type.IsNested && (type.IsEnum || typeof(Exception).IsAssignableFrom(type)))
            .ToDictionary(
                type => type.Name.Split('`')[0],
                type => type.IsEnum ? "Models" : "Exceptions",
                StringComparer.Ordinal);
        var violations = new List<string>();

        foreach (var path in TestRepository.EnumerateProductionFiles(root, "*.cs"))
        {
            var relativePath = Path.GetRelativePath(root, path);
            var folder = relativePath.Split(Path.DirectorySeparatorChar)[0];
            // The shared source rule checks interface placement.
            if (folder == "Abstractions")
                continue;

            var name = Path.GetFileNameWithoutExtension(path);
            var expectedFolder = foldersByType.GetValueOrDefault(name) ?? (name switch
            {
                _ when name.EndsWith("Request", StringComparison.Ordinal) => "Requests",
                _ when name.EndsWith("Response", StringComparison.Ordinal) => "Responses",
                _ => null
            });
            var categoryFolder = folder is "Requests" or "Responses" or "Exceptions";

            if (expectedFolder is not null && expectedFolder != folder)
                violations.Add($"{relativePath}: expected the {expectedFolder} folder.");
            else if (expectedFolder is null && categoryFolder)
                violations.Add($"{relativePath}: this declaration does not belong in {folder}.");
        }

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }


    [TestMethod]
    public void EndpointSignaturesOnlyExposeContractsOrFrameworkTypes()
    {
        AssertInterfaceClosure(typeof(IEndpoints));
    }


    [TestMethod]
    public void RuntimeNotificationAndSettingsSignaturesOnlyExposeContractsOrFrameworkTypes()
    {
        Type[] contracts =
        [
            typeof(IBackendRuntimeClient),
            typeof(IFrontendBackendClient<IEndpoints>),
            typeof(IFrontendChangeNotificationClient),
            typeof(IFrontendChangeNotificationSubscription),
            typeof(IFrontendChangeStreamClient),
            typeof(IBackgroundSyncSettingsClient),
            typeof(IBackgroundSyncSettingsStore)
        ];

        foreach (var contract in contracts)
            AssertInterfaceClosure(contract);
    }


    [TestMethod]
    public void FrontendReferencesCoreWithoutBackendImplementation()
    {
        var references = TestRepository.ReadProjectReferences(Path.Combine(
            TestRepository.Root, "Common", "Frontend", "PasswordManagerLocal.Common.Frontend.csproj"));

        Assert.IsTrue(references.Any(reference => reference.EndsWith(
            "PasswordManagerLocal.Common.Core.csproj", StringComparison.OrdinalIgnoreCase)));
        Assert.IsFalse(references.Any(reference => reference.Contains(
            "PasswordManagerLocal.Common.Backend", StringComparison.OrdinalIgnoreCase)));
        Assert.IsFalse(references.Any(reference => reference.Contains(
            "Runtime.Abstractions", StringComparison.OrdinalIgnoreCase)));
    }


    [TestMethod]
    public void LoginRequest_RoundTripsThroughSourceGeneratedSerialization()
    {
        var source = new LoginRequest
        {
            Username = "contracts-roundtrip",
            Password = [1, 2, 3, 4],
            RememberMe = true
        };

        var json = JsonSerializer.Serialize(source, EndpointContractsJsonContext.Default.LoginRequest);
        var roundTrip = JsonSerializer.Deserialize(json, EndpointContractsJsonContext.Default.LoginRequest);

        Assert.IsNotNull(roundTrip);
        Assert.AreEqual(source.Username, roundTrip.Username);
        CollectionAssert.AreEqual(source.Password, roundTrip.Password);
        Assert.AreEqual(source.RememberMe, roundTrip.RememberMe);
    }


    [TestMethod]
    public void PasswordOnlyLoginShapeRequiresAnExplicitFlagAndAnEmptyUsername()
    {
        var named = new LoginRequest { Username = "named-user", Password = [1] };
        var options = EndpointContractsJsonContext.Default.LoginRequest;
        var namedJson = JsonSerializer.Serialize(named, options);
        using var namedDocument = JsonDocument.Parse(namedJson);
        Assert.IsFalse(namedDocument.RootElement.TryGetProperty("useSingleUserMode", out _));
        Assert.IsTrue(named.Validate());
        named.Username = string.Empty;
        Assert.IsFalse(named.Validate());

        named.UseSingleUserMode = true;
        var roundTrip = JsonSerializer.Deserialize(JsonSerializer.Serialize(named, options), options);
        Assert.IsNotNull(roundTrip);
        Assert.IsTrue(roundTrip.UseSingleUserMode);
        Assert.IsTrue(roundTrip.Validate());
        roundTrip.Username = "named-user";
        Assert.IsFalse(roundTrip.Validate());
    }


    [TestMethod]
    public void ProfileUpdateKeepsExistingJsonKeysAndOmissionRules()
    {
        var request = new UpdateUserProfileRequest
        {
            Token = new Guid("7119e489-6646-48d3-83eb-651f9bc1fb8b"),
            NewEamil = string.Empty,
            newFirstName = "Ada"
        };

        using var document = JsonDocument.Parse(
            JsonSerializer.Serialize(request, EndpointContractsJsonContext.Default.UpdateUserProfileRequest));
        var payload = document.RootElement;

        Assert.AreEqual(string.Empty, payload.GetProperty("newEamil").GetString());
        Assert.AreEqual("Ada", payload.GetProperty("newFirstName").GetString());
        Assert.IsFalse(payload.TryGetProperty("newLastName", out _));
    }


    [TestMethod]
    public void NotificationContractContainsMetadataOnly()
    {
        var properties = typeof(FrontendChangeNotification).GetProperties()
            .Select(property => property.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();

        CollectionAssert.AreEqual(
            new[] { "OccurredAtUtc", "RuntimeInstanceId", "Scope", "Sequence", "UserId" },
            properties);
    }


    [TestMethod]
    public void NotificationCompositeFlagsMatchPublishedScopes()
    {
        Assert.AreEqual(FrontendChangeScope.UserProfile | FrontendChangeScope.Passwords | FrontendChangeScope.Devices,
            Enum.Parse<FrontendChangeScope>(nameof(FrontendChangeScope.AllAuthenticatedData)));
        Assert.AreEqual((FrontendChangeScope)255,
            Enum.Parse<FrontendChangeScope>(nameof(FrontendChangeScope.Everything)));
    }


    private static void AssertInterfaceClosure(Type contract)
    {
        var contractsAssembly = typeof(IEndpoints).Assembly;
        foreach (var method in contract.GetMethods())
        {
            var member = $"{contract.Name}.{method.Name}";
            AssertContractClosure(method.ReturnType, contractsAssembly, member);
            foreach (var parameter in method.GetParameters())
                AssertContractClosure(parameter.ParameterType, contractsAssembly, member);
        }
    }


    private static void AssertContractClosure(Type type, Assembly contractsAssembly, string methodName)
    {
        if (type.IsByRef || type.IsArray)
        {
            AssertContractClosure(type.GetElementType()!, contractsAssembly, methodName);
            return;
        }

        if (type.IsGenericType)
        {
            AssertAllowedAssembly(type.GetGenericTypeDefinition(), contractsAssembly, methodName);
            foreach (var argument in type.GetGenericArguments())
                AssertContractClosure(argument, contractsAssembly, methodName);
            return;
        }

        AssertAllowedAssembly(type, contractsAssembly, methodName);
    }


    private static void AssertAllowedAssembly(Type type, Assembly contractsAssembly, string methodName)
    {
        if (type == typeof(void) || type.Assembly == typeof(string).Assembly)
            return;

        if (type.Assembly == contractsAssembly &&
            type.Namespace != typeof(IApplicationPreferencesStore).Namespace &&
            type.Namespace != typeof(FileApplicationPreferencesStore).Namespace)
            return;

        Assert.Fail($"Contract member '{methodName}' exposes non-contract type '{type.FullName}'.");
    }
}
