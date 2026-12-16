using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Windows.EndpointRpc.Server.Authorization;
using PasswordManagerLocal.Windows.EndpointRpc.Server.Transport;
using PasswordManagerLocal.Windows.IPC.Server;
using PasswordManagerLocal.Windows.Tests.Fakes.EndpointRpc;
using PasswordManagerLocal.Windows.Tests.Fakes.EndpointRpc.Endpoints;
using PasswordManagerLocal.Windows.Tests.Fakes.EndpointRpc.Transport;

namespace PasswordManagerLocal.Windows.Tests.EndpointRpc.Server;

[TestClass]
[DoNotParallelize]
public sealed class EndpointRpcSessionFactoryTests
{
    [TestMethod]
    public async Task CreateThroughSharedFactoryContractReturnsSessionThatOwnsConnection()
    {
        var connection = new HostAdapterTestConnection();
        await using var endpointFactory = CreateFactory();
        IWindowsIpcServerSessionFactory genericFactory = endpointFactory;

        var session = genericFactory.Create(connection);

        Assert.IsInstanceOfType(session, typeof(WindowsIpcServerConnectionSession));
        await session.DisposeAsync();
        Assert.AreEqual(1, connection.DisposeCount);
    }


    private static EndpointRpcServerSessionFactory CreateFactory()
    {
        var admissionPolicy = new ControllableEndpointRpcAdmissionPolicy();
        var authorizer = new EndpointRpcConnectionAuthorizer(
            new FakeEndpointUiRegistrationResolver(),
            admissionPolicy);
        return new EndpointRpcServerSessionFactory(
            new FixedEndpointRpcEndpointAdapter(new SuccessfulRecordingEndpoints()),
            authorizer,
            admissionPolicy);
    }

}
