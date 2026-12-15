using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Windows.Frontend.Activation;
using PasswordManagerLocal.Windows.Agent.Backend;
using PasswordManagerLocal.Windows.Agent.Hosting;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Windows.Tests.IPC.Dependency;

[TestClass]
public sealed class WindowsRuntimeOwnershipArchitectureTests
{
    [TestMethod]
    public void AgentReferencesBackendAndEndpointServerWithoutManagedUiDependencies()
    {
        var agent = typeof(WindowsAgentHost).Assembly;
        Assert.AreEqual(agent, typeof(WindowsBackendRuntimeFactory).Assembly);
        Assert.AreEqual(agent, typeof(WindowsLocalDiscoveryNetworkLease).Assembly);
        Assert.AreEqual(agent, typeof(DpapiKeyProtector).Assembly);

        var references = agent.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty).ToArray();
        foreach (var required in new[]
        {
            "PasswordManagerLocal.Common.Backend",
            "PasswordManagerLocal.Windows.EndpointRpc.Server"
        })
            CollectionAssert.Contains(references, required);
        foreach (var forbidden in new[]
        {
            "PasswordManagerLocal.Windows.Backend",
            "PasswordManagerLocal.Windows.EndpointRpc.Client", "PasswordManagerLocal.Common.Frontend",
            "PasswordManagerLocal.Windows.Frontend", "System.Windows.Forms", "PresentationCore", "PresentationFramework"
        })
            CollectionAssert.DoesNotContain(references, forbidden);
        Assert.IsFalse(references.Any(name => name.StartsWith("Avalonia", StringComparison.Ordinal)
            || name.StartsWith("ReactiveUI", StringComparison.Ordinal)));

        var project = System.Xml.Linq.XDocument.Load(Path.Combine(
            TestRepository.Root, "Windows", "Agent", "PasswordManagerLocal.Windows.Agent.csproj"));
        foreach (var property in new[] { "UseWindowsForms", "UseWPF" })
            Assert.IsFalse(project.Descendants(property).Any(element =>
                string.Equals(element.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase)), property);
    }


    [TestMethod]
    public void EndpointHostConfiguresOneProductionConnection()
    {
        var source = File.ReadAllText(Path.Combine(TestRepository.Root, "Windows", "Agent", "Endpoint", "WindowsAgentEndpointHost.cs"));
        var declaredLimit = typeof(PasswordManagerLocal.Windows.Agent.Endpoint.WindowsAgentEndpointHost)
            .GetField(nameof(PasswordManagerLocal.Windows.Agent.Endpoint.WindowsAgentEndpointHost.MaximumActiveEndpointConnections))
            ?.GetRawConstantValue();

        Assert.AreEqual(1, (int)(declaredLimit ?? throw new InvalidOperationException("Missing endpoint connection limit.")));
        StringAssert.Contains(source, "new WindowsIpcServerHostOptions(MaximumActiveEndpointConnections)");
    }


    [TestMethod]
    public void WindowsUiAssemblyRetainsFrontendActivationAndIpcOnly()
    {
        var references = typeof(AvaloniaWindowActivationBridge).Assembly
            .GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .ToArray();

        Assert.IsTrue(references.Contains("PasswordManagerLocal.Common.Frontend"));
        Assert.IsTrue(references.Contains("PasswordManagerLocal.Common.Core"));
        Assert.IsTrue(references.Contains("PasswordManagerLocal.Windows.EndpointRpc.Client"));
        Assert.IsTrue(references.Contains("PasswordManagerLocal.Windows.Ipc"));
        Assert.IsFalse(references.Contains("PasswordManagerLocal.Windows.EndpointRpc.Server"));
        Assert.IsFalse(references.Contains("PasswordManagerLocal.Common.Backend"));
        Assert.IsFalse(references.Contains("PasswordManagerLocal.Windows.Agent"));
    }
}
