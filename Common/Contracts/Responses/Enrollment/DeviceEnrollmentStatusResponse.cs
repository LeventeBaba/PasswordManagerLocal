using PasswordManagerLocal.Common.Contracts.Models.Enrollment;


namespace PasswordManagerLocal.Common.Contracts.Responses.Enrollment;

public sealed class DeviceEnrollmentStatusResponse
{
    public DeviceEnrollmentState State { get; set; }
    public DeviceEnrollmentErrorCode ErrorCode { get; set; } = DeviceEnrollmentErrorCode.Unknown;
    public string? ErrorMessage { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }

    public bool IsCompleted => State == DeviceEnrollmentState.Completed;
    public bool IsFinished => State is DeviceEnrollmentState.None or DeviceEnrollmentState.Completed or
        DeviceEnrollmentState.Failed or DeviceEnrollmentState.Expired or DeviceEnrollmentState.Cancelled;
}
