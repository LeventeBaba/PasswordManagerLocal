using PasswordManagerLocal.Common.Contracts.Models.Devices;


namespace PasswordManagerLocal.Common.Contracts.Responses.Devices;

public sealed class LocalDeviceInfoResponse
{
    public Guid DeviceId { get; set; }
    public string TlsCertFingerprint { get; set; } = string.Empty;
    public DeviceType DeviceType { get; set; }
    public bool IsSyncOn { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
