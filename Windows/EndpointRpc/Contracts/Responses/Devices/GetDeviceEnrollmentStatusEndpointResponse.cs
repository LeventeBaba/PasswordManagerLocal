using PasswordManagerLocal.Common.Core.Responses.Enrollment;


namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Devices;

public sealed class GetDeviceEnrollmentStatusEndpointResponse
{
    public DeviceEnrollmentStatusResponse Status { get; set; } = new();
}
