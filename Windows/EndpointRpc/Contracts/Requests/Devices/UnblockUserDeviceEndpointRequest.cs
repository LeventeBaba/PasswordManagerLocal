namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Devices;

public sealed class UnblockUserDeviceEndpointRequest
{
    public Guid Token { get; set; }
    public Guid DeviceId { get; set; }
}
