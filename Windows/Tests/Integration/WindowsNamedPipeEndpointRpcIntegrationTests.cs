using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Windows.EndpointRpc.Server.Authorization;
using PasswordManagerLocal.Windows.EndpointRpc.Server.Transport;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts;
using PasswordManagerLocal.Windows.IPC.Server;
using System.Diagnostics;
using PasswordManagerLocal.Common.Core.Exceptions;
using PasswordManagerLocal.Common.Core.Models;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Serialization;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Validation;
using PasswordManagerLocal.Windows.EndpointRpc.Client.Exceptions;
using PasswordManagerLocal.Windows.EndpointRpc.Client.Invocation;
using PasswordManagerLocal.Windows.EndpointRpc.Client.Transport;
using PasswordManagerLocal.Windows.Tests.Fakes.EndpointRpc;
using PasswordManagerLocal.Windows.Tests.Fakes.EndpointRpc.Endpoints;
using PasswordManagerLocal.Windows.Tests.Fakes.EndpointRpc.Transport;
using PasswordManagerLocal.Windows.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Windows.Tests.Integration;

[TestClass]
[DoNotParallelize]
public sealed class WindowsNamedPipeEndpointRpcIntegrationTests
{
    [TestMethod]
    [Timeout(25_000)]
    public async Task RealEndpointPipeCorrelatesOutOfOrderConcurrentResponses()
    {
        EnsureWindows();
        var identity = CreateIdentity();
        var resolver = CreateResolver(identity);
        var admission = new ControllableEndpointRpcAdmissionPolicy();
        var endpoints = new OutOfOrderEndpointTestEndpoints();
        var pipeName = UniquePipeName();
        await using var factory = new EndpointRpcServerSessionFactory(
            new FixedEndpointRpcEndpointAdapter(endpoints),
            new EndpointRpcConnectionAuthorizer(resolver, admission),
            admission);
        await using var host = new WindowsIpcServerHost(
            new WindowsNamedPipeServer(pipeName, new IpcFrameCodec()),
            factory,
            new WindowsIpcServerHostOptions(maximumActiveConnections: 4));
        await host.StartAsync();
        await using var transport = await new WindowsNamedPipeEndpointRpcConnector(pipeName, identity)
            .ConnectAsync();
        await using var proxy = new NamedPipeEndpointsProxy(
            transport,
            new EndpointRpcSerializer(),
            new EndpointRpcContractValidator());

        var blocked = proxy.LogoutAsync(EndpointRpcTestData.Token);
        PasswordManagerLocal.Common.Core.Responses.Devices.LocalDeviceInfoResponse device;
        try
        {
            await endpoints.LogoutStarted.WaitAsync(TimeSpan.FromSeconds(5));
            device = await proxy.GetLocalDeviceInfoAsync().WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            endpoints.ReleaseLogout();
        }
        await blocked.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.AreEqual(EndpointRpcTestData.ItemId, device.DeviceId);
        Assert.AreEqual("endpoint-rpc-test-fingerprint", device.TlsCertFingerprint);
    }


    [TestMethod]
    [Timeout(25_000)]
    public async Task RealEndpointPipeRejectsConcurrentReplacementThenAllowsItAfterDisconnect()
    {
        EnsureWindows();
        var identity = CreateIdentity();
        var resolver = CreateResolver(identity);
        var admission = new ControllableEndpointRpcAdmissionPolicy();
        var pipeName = UniquePipeName();
        await using var factory = new EndpointRpcServerSessionFactory(
            new FixedEndpointRpcEndpointAdapter(new SuccessfulRecordingEndpoints()),
            new EndpointRpcConnectionAuthorizer(resolver, admission),
            admission);
        await using var host = new WindowsIpcServerHost(
            new WindowsNamedPipeServer(pipeName, new IpcFrameCodec()),
            factory,
            new WindowsIpcServerHostOptions(maximumActiveConnections: 4));
        await host.StartAsync();
        var connector = new WindowsNamedPipeEndpointRpcConnector(pipeName, identity);
        await using var first = await connector.ConnectAsync();

        var conflict = await Assert.ThrowsAsync<EndpointRpcRemoteException>(async () =>
        {
            await using var ignored = await connector.ConnectAsync();
        });
        Assert.AreEqual(EndpointRpcErrorCode.Conflict, conflict.Error.ErrorCode);

        await first.DisposeAsync();
        await WaitForAsync(() => host.ActiveSessionCount == 0, TimeSpan.FromSeconds(5));
        await using var replacement = await connector.ConnectAsync();

        Assert.IsTrue(replacement.IsConnected);
    }


    [TestMethod]
    [Timeout(20_000)]
    public async Task RealEndpointPipeRejectsRequestsAfterRegistrationGenerationBecomesStale()
    {
        EnsureWindows();
        var identity = CreateIdentity();
        var resolver = CreateResolver(identity);
        var admission = new ControllableEndpointRpcAdmissionPolicy();
        var pipeName = UniquePipeName();
        await using var factory = new EndpointRpcServerSessionFactory(
            new FixedEndpointRpcEndpointAdapter(new SuccessfulRecordingEndpoints()),
            new EndpointRpcConnectionAuthorizer(resolver, admission),
            admission);
        await using var host = new WindowsIpcServerHost(
            new WindowsNamedPipeServer(pipeName, new IpcFrameCodec()),
            factory);
        await host.StartAsync();
        await using var transport = await new WindowsNamedPipeEndpointRpcConnector(pipeName, identity)
            .ConnectAsync();
        await using var proxy = new NamedPipeEndpointsProxy(
            transport,
            new EndpointRpcSerializer(),
            new EndpointRpcContractValidator());
        resolver.RegistrationGeneration++;

        var exception = await Assert.ThrowsAsync<EndpointFailureException>(() =>
            proxy.GetLocalDeviceInfoAsync());

        Assert.AreEqual(EndpointFailureKind.Generic, exception.FailureKind);
        var remote = Assert.IsInstanceOfType<EndpointRpcRemoteException>(exception.InnerException);
        Assert.AreEqual(EndpointRpcErrorCode.AuthorizationFailed, remote.Error.ErrorCode);
    }


    private static PasswordManagerLocal.Windows.IPC.Contracts.Handshake.WindowsUiIpcIdentity CreateIdentity() =>
        new(
            Environment.ProcessId,
            Process.GetCurrentProcess().SessionId,
            Guid.NewGuid());


    private static FakeEndpointUiRegistrationResolver CreateResolver(
        PasswordManagerLocal.Windows.IPC.Contracts.Handshake.WindowsUiIpcIdentity identity) =>
        new()
        {
            ExpectedProcessId = identity.ProcessId,
            ExpectedWindowsSessionId = identity.WindowsSessionId,
            ExpectedInstanceId = identity.InstanceId,
            RegistrationGeneration = 1
        };


    private static async Task WaitForAsync(Func<bool> condition, TimeSpan timeout)
    {
        using var cancellation = new CancellationTokenSource(timeout);
        while (!condition())
            await Task.Delay(10, cancellation.Token);
    }


    private static string UniquePipeName() =>
        $"PasswordManagerLocal.Tests.EndpointRpc.Endpoint.{Guid.NewGuid():N}";


    private static void EnsureWindows()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("This endpoint named-pipe integration test requires Windows.");
    }
}
