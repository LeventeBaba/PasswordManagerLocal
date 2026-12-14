namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Devices;

public interface IDeviceService :
    ILocalDeviceSettingsService,
    IUserDeviceQueryService,
    IUserDeviceSettingsService,
    IUserDeviceDisconnectionService
{
}
