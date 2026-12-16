using PasswordManagerLocal.Common.Core.Responses.Devices;


namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Devices;

public sealed class GetUserDevicesEndpointResponse
{
    public IReadOnlyList<UserDeviceInfoResponse> Devices { get; set; } = [];
}
