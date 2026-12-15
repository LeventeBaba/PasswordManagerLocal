using PasswordManagerLocal.Common.Core.Responses.Devices;


namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses;

public sealed class GetLocalDeviceInfoEndpointResponse
{
    public LocalDeviceInfoResponse Device { get; set; } = new();
}
