using PasswordManagerLocal.Common.Contracts.Models.Devices;
using PasswordManagerLocal.Common.Contracts.Models.Enrollment;

namespace PasswordManagerLocal.Common.Contracts.Responses.Enrollment;

public sealed class DeviceEnrollmentInfoResponse
{
    public bool Ok { get; set; }
    public DeviceEnrollmentErrorCode ErrorCode { get; set; } = DeviceEnrollmentErrorCode.Unknown;
    public string? Error { get; set; }
    public Guid DeviceId { get; set; }
    public Guid OriginInstanceId { get; set; }
    public DeviceType DeviceType { get; set; }
    public string TlsCertFingerprint { get; set; } = string.Empty;
    public byte[] SignPublicKey { get; set; } = [];
    public byte[] AgreementPublicKey { get; set; } = [];
}
