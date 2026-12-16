using PasswordManagerLocal.Common.Core.Responses.Devices;


namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Devices;

public sealed class DisconnectUserDeviceEndpointResponse
{
    public DeviceRemovalResultResponse Result { get; set; } = new();
}
