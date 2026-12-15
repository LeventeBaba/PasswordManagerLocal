using PasswordManagerLocal.Common.Contracts.Responses.Devices;


namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Devices;

public interface IUserDeviceDisconnectionService
{
    Task<DeviceRemovalResultResponse> DisconnectUserDeviceAsync(
        Guid token,
        Guid deviceId,
        byte[] masterPassword,
        CancellationToken ct = default);
}
