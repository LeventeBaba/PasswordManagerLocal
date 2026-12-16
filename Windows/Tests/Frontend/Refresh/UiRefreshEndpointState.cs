using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Responses;
using PasswordManagerLocal.Common.Core.Responses.Devices;
using PasswordManagerLocal.Common.Core.Responses.Vault;
using PasswordManagerLocal.Common.Tests.TestInfrastructure.Ui;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Accounts;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Authentication;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Devices;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Passwords;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Serialization;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Validation;

namespace PasswordManagerLocal.Windows.Tests.Frontend.Refresh;

internal sealed class UiRefreshEndpointState
{
    private readonly UiTestProgress _progress;
    private readonly EndpointRpcContractValidator _validator = new();
    public UiRefreshEndpointState(UiTestProgress progress) => _progress = progress;
    private readonly Guid _token = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private readonly Guid _passwordId = Guid.Parse("20000000-0000-0000-0000-000000000002");
    private readonly Guid _deviceId = Guid.Parse("30000000-0000-0000-0000-000000000003");
    public Guid UserId { get; } = Guid.Parse("40000000-0000-0000-0000-000000000004");
    public string PasswordName { get; set; } = "Initial password";
    public string FirstName { get; set; } = "InitialFirstName";
    public string DeviceName { get; set; } = "Initial remote device";
    public bool IsOnline { get; set; }

    public Task<byte[]> RespondAsync(EndpointOperationId operation, byte[] _, CancellationToken token)
    {
        _progress.Record($"Endpoint read: {operation}.");
        token.ThrowIfCancellationRequested();
        object result = operation switch
        {
            EndpointOperationId.RestoreRememberedSessions => new RestoreRememberedSessionsEndpointResponse { Tokens = [_token] },
            EndpointOperationId.GetAuthSessionStatus => new GetAuthSessionStatusEndpointResponse
            {
                Status = new AuthSessionStatusResponse { IsAuthenticated = true, ExpiresAtUtc = DateTimeOffset.UtcNow.AddHours(1) }
            },
            EndpointOperationId.GetUserProfileInfo => new GetUserProfileInfoEndpointResponse
            {
                Profile = new UserProfileInfoResponse
                {
                    UId = UserId, Username = "RefreshUser", FirstName = FirstName, LastName = "Fixture",
                    Email = "refresh@example.invalid", RegistrationDate = DateTime.UnixEpoch,
                    RegistrationTimeZoneId = "UTC", RegistrationDeviceType = DeviceType.WindowsPc,
                    IsRememberMeEnabled = true
                }
            },
            EndpointOperationId.GetSavedPasswords => new GetSavedPasswordsEndpointResponse
            {
                Passwords = new SavedPasswordsResponse
                {
                    Passwords = [new PasswordInfoResponse
                    {
                        Id = _passwordId, Name = PasswordName, Color = "#FF2D6AE3",
                        CreatedAt = DateTime.UnixEpoch, LastUpdatedAt = DateTime.UnixEpoch
                    }]
                }
            },
            EndpointOperationId.GetUserDevices => new GetUserDevicesEndpointResponse { Devices = Devices() },
            EndpointOperationId.GetLocalDeviceInfo => new GetLocalDeviceInfoEndpointResponse
            {
                Device = new LocalDeviceInfoResponse { DeviceId = Guid.Parse("50000000-0000-0000-0000-000000000005"),
                    TlsCertFingerprint = "LOCAL", DeviceType = DeviceType.WindowsPc, IsSyncOn = true }
            },
            EndpointOperationId.GetLocalUserSyncOn => new GetLocalUserSyncOnEndpointResponse { IsSyncOn = true },
            _ => throw new AssertFailedException($"Unexpected endpoint operation: {operation}")
        };
        try
        {
            _validator.ValidateResponse(operation, result);
        }
        catch (EndpointRpcPayloadException exception)
        {
            _progress.Record($"Controlled endpoint response rejected for {operation}: {exception.Message}");
            throw;
        }
        return Task.FromResult(JsonSerializer.SerializeToUtf8Bytes(result,
            EndpointRpcJsonContext.Default.GetTypeInfo(result.GetType())!));
    }


    private IReadOnlyList<UserDeviceInfoResponse> Devices() => [new()
    {
        DeviceId = _deviceId, Name = DeviceName, IsOnline = IsOnline, IsTrusted = true,
        IsSyncOn = true, DeviceType = DeviceType.WindowsPc, TlsCertFingerprint = "ABCD", LinkedAt = DateTimeOffset.UnixEpoch
    }];

}
