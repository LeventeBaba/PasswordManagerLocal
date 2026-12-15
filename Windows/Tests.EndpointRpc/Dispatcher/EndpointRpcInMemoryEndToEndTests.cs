using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Windows.EndpointRpc.Client;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts;
using PasswordManagerLocal.Windows.EndpointRpc.Serialization;
using PasswordManagerLocal.Windows.EndpointRpc.Server;
using PasswordManagerLocal.Windows.Tests.EndpointRpc.Infrastructure;
using PasswordManagerLocal.Windows.EndpointRpc.Validation;
using PasswordManagerLocal.Common.Contracts.Exceptions;
using PasswordManagerLocal.Common.Contracts.Requests.Authentication;
using PasswordManagerLocal.Common.Contracts.Requests.Tags;
using PasswordManagerLocal.Common.Contracts.Models;

namespace PasswordManagerLocal.Windows.Tests.EndpointRpc.Dispatcher;

[TestClass]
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
    [DataRow(false, DisplayName = "Unknown username")]
    [DataRow(true, DisplayName = "Incorrect password")]
    public async Task RejectedCredentialsRoundTripAsAConclusiveAuthenticationFailure(bool usernameExists)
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
            Username = "ValidUser1",
            Password = EndpointRpcTestData.Password()
        }));

        Assert.AreEqual(EndpointFailureKind.InvalidCredentials, failure.FailureKind);
        var remoteFailure = Assert.IsInstanceOfType<EndpointRpcRemoteException>(failure.InnerException);
        Assert.AreEqual(EndpointRpcErrorCode.AuthenticationFailed, remoteFailure.Error.ErrorCode);
        Assert.AreEqual(EndpointMutationOutcome.NotCommitted, remoteFailure.Error.MutationOutcome);
        Assert.AreEqual("Authentication failed.", remoteFailure.Error.SafeMessage);
        Assert.AreEqual(1, transport.PublicRequestCount);
    }

    private sealed class RejectedLoginEndpoints(Exception failure) : ThrowingRecordingEndpoints
    {
        public override Task<Guid> LoginAsync(LoginRequest request, CancellationToken ct = default) =>
            Task.FromException<Guid>(failure);
    }
}
