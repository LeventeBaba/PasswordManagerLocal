namespace PasswordManagerLocal.Common.Backend.Sync.Snapshots;

public sealed record UserSnapshotReceiptResult(
    Guid UserId,
    Guid OriginDeviceId,
    Guid OriginInstanceId,
    long OriginRevision,
    byte[] SnapshotHash,
    UserSnapshotReceiptState State,
    string? Detail = null);
