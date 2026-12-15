using PasswordManagerLocal.Common.Contracts.Responses.Enrollment;


namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses;

public sealed class StartDeviceEnrollmentEndpointResponse
{
    public DeviceEnrollmentCodeResponse Enrollment { get; set; } = new();
}
