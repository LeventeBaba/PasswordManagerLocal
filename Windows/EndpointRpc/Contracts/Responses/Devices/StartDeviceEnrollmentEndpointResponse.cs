using PasswordManagerLocal.Common.Core.Responses.Enrollment;


namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Devices;

public sealed class StartDeviceEnrollmentEndpointResponse
{
    public DeviceEnrollmentCodeResponse Enrollment { get; set; } = new();
}
