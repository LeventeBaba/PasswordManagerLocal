using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts;
using PasswordManagerLocal.Windows.EndpointRpc.Server.Dispatch;
using PasswordManagerLocal.Windows.EndpointRpc.Server.Transport;
using PasswordManagerLocal.Common.Core.Exceptions;
using PasswordManagerLocal.Common.Core.Requests.Authentication;
using PasswordManagerLocal.Common.Core.Requests.Tags;
using PasswordManagerLocal.Common.Core.Models;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Serialization;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Validation;
using PasswordManagerLocal.Windows.EndpointRpc.Client.Exceptions;
using PasswordManagerLocal.Windows.EndpointRpc.Client.Invocation;
using PasswordManagerLocal.Windows.Tests.Fakes.EndpointRpc;
using PasswordManagerLocal.Windows.Tests.Fakes.EndpointRpc.Endpoints;
using PasswordManagerLocal.Windows.Tests.Fakes.EndpointRpc.Transport;
using PasswordManagerLocal.Windows.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Windows.Tests.EndpointRpc.EndToEnd;

[TestClass]
[DoNotParallelize]
public sealed class EndpointRpcInMemoryEndToEndTests
{
    [TestMethod]
    public async Task RepresentativeEndpointFamiliesRoundTripThroughProxyIpcHandlerAndDispatcher()
    {
        var endpoints = new SuccessfulRecordingEndpoints();
        var serializer = new EndpointRpcSerializer();
        var validator = new EndpointRpcContractValidator();
        var codec = new EndpointRpcMessageCodec(serializer);
        await using var dispatcher = new EndpointRpcDispatcher(
            new FixedEndpointRpcEndpointAdapter(endpoints),
            serializer,
            validator,
            new EndpointRpcBackendErrorMapper());
        var handler = new EndpointRpcWindowsIpcRequestHandler(
            dispatcher,
            codec,
            validator,
            new ControllableEndpointRpcAdmissionPolicy());
        await using var transport = new InMemoryEndpointRpcTransport(handler, codec);
        var proxy = new NamedPipeEndpointsProxy(transport, serializer, validator);

        var loginToken = await proxy.LoginAsync(new LoginRequest
        {
            Username = "ValidUser1",
            Password = EndpointRpcTestData.Password(),
            RememberMe = true
        });
        var profile = await proxy.GetUserProfileInfoAsync(loginToken);
        var devices = await proxy.GetUserDevicesAsync(loginToken);
        var saved = await proxy.GetSavedPasswordsAsync(loginToken);
        await proxy.AddPasswordTagAsync(loginToken, new NewPasswordTagRequest { Name = "Work", Color = "#FF14B8A6" });
        var restored = await proxy.RestoreRememberedSessionsAsync();
        await proxy.DeleteUserAccountAsync(loginToken, EndpointRpcTestData.Password());

        Assert.AreEqual(EndpointRpcTestData.Token, loginToken);
        Assert.AreEqual("ValidUser1", profile.Username);
        Assert.IsEmpty(devices);
        Assert.IsEmpty(saved.Passwords);
        CollectionAssert.Contains(endpoints.Calls, nameof(endpoints.LoginAsync));
        CollectionAssert.Contains(endpoints.Calls, nameof(endpoints.GetUserProfileInfoAsync));
        CollectionAssert.Contains(endpoints.Calls, nameof(endpoints.GetUserDevicesAsync));
        CollectionAssert.Contains(endpoints.Calls, nameof(endpoints.GetSavedPasswordsAsync));
        CollectionAssert.Contains(endpoints.Calls, nameof(endpoints.AddPasswordTagAsync));
        CollectionAssert.AreEqual(new[] { EndpointRpcTestData.Token }, restored.ToArray());
        CollectionAssert.Contains(endpoints.Calls, nameof(endpoints.DeleteUserAccountAsync));
    }


    [TestMethod]
    [DataRow(false, false, DisplayName = "Unknown username")]
    [DataRow(true, false, DisplayName = "Incorrect password")]
    [DataRow(true, true, DisplayName = "Password-only rejection")]
    public async Task RejectedCredentialsRoundTripAsAConclusiveAuthenticationFailure(
        bool usernameExists, bool useSingleUserMode)
    {
        Exception backendFailure = usernameExists
            ? new UnauthorizedAccessException("The password did not match.")
            : new UserNotFoundException("The username was not found.");
        var serializer = new EndpointRpcSerializer();
        var validator = new EndpointRpcContractValidator();
        var codec = new EndpointRpcMessageCodec(serializer);
        await using var dispatcher = new EndpointRpcDispatcher(
            new FixedEndpointRpcEndpointAdapter(new RejectedLoginEndpoints(backendFailure)),
            serializer,
            validator,
            new EndpointRpcBackendErrorMapper());
        var handler = new EndpointRpcWindowsIpcRequestHandler(
            dispatcher,
            codec,
            validator,
            new ControllableEndpointRpcAdmissionPolicy());
        await using var transport = new InMemoryEndpointRpcTransport(handler, codec);
        await using var proxy = new NamedPipeEndpointsProxy(transport, serializer, validator);

        var failure = await Assert.ThrowsExactlyAsync<EndpointFailureException>(() => proxy.LoginAsync(new LoginRequest
        {
            Username = useSingleUserMode ? string.Empty : "ValidUser1",
            Password = EndpointRpcTestData.Password(),
            UseSingleUserMode = useSingleUserMode
        }));

        Assert.AreEqual(EndpointFailureKind.InvalidCredentials, failure.FailureKind);
        var remoteFailure = Assert.IsInstanceOfType<EndpointRpcRemoteException>(failure.InnerException);
        Assert.AreEqual(EndpointRpcErrorCode.AuthenticationFailed, remoteFailure.Error.ErrorCode);
        Assert.AreEqual(EndpointMutationOutcome.NotCommitted, remoteFailure.Error.MutationOutcome);
        Assert.AreEqual("Authentication failed.", remoteFailure.Error.SafeMessage);
        Assert.AreEqual(1, transport.PublicRequestCount);
    }
}
