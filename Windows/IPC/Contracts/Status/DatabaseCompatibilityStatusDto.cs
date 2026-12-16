namespace PasswordManagerLocal.Windows.IPC.Contracts.Status;

public sealed record DatabaseCompatibilityStatusDto(
    int? DetectedVersion,
    int OldestSupportedVersion,
    int CurrentVersion);
