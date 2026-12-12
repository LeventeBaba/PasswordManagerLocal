namespace PasswordManagerLocal.Common.Backend.Models;

public sealed record UserSnapshotInventoryMetadata(
    Guid UserId,
    Guid OriginDeviceId,
    Guid OriginInstanceId,
    long UserKeyEpoch,
    long OriginRevision,
    long MembershipEpoch,
    UserSyncSnapshotStatus Status,
    byte[] SnapshotHash,
    byte[] OriginSignPublicKey,
    byte[]? ConflictingSnapshotHash);
