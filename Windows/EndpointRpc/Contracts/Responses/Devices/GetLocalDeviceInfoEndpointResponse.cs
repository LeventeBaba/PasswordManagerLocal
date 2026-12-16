using PasswordManagerLocal.Common.Core.Responses.Devices;


namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Devices;

public sealed class GetLocalDeviceInfoEndpointResponse
{
    public LocalDeviceInfoResponse Device { get; set; } = new();
}
