using Microsoft.Data.Sqlite;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Repositories;

namespace PasswordManagerLocal.Common.Backend.Persistence;

internal static class SqliteRowReaders
{
    internal static Device ReadDevice(SqliteDataReader row, int offset) => new()
    {
        Id = row.GetGuid(offset),
        BlockedAt = row.NullableUtcOffset(offset + 1),
        BlockedReason = row.NullableText(offset + 2),
        DeviceType = (DeviceType)row.GetByte(offset + 3),
        IntegrityHash = row.Blob(offset + 4),
        InvalidSyncAttemptCount = row.GetInt32(offset + 5),
        IsBlocked = row.GetBoolean(offset + 6),
        IsTrusted = row.GetBoolean(offset + 7),
        LastInvalidSyncAttemptAt = row.NullableUtcOffset(offset + 8),
        LastKnownHash = row.Blob(offset + 9),
        LastModifiedAt = row.UtcOffset(offset + 10),
        LastSeen = row.UtcDateTime(offset + 11),
        LastSync = row.UtcDateTime(offset + 12),
        PublicKey = row.Blob(offset + 13),
        SignPublicKey = row.Blob(offset + 14),
        SignPublicKeyHash = row.Blob(offset + 15),
        TlsCertFingerprint = row.GetString(offset + 16)
    };


    internal static UserDevice ReadUserDevice(SqliteDataReader row, int offset)
    {
        var link = new UserDevice
        {
            UserId = row.GetGuid(offset),
            DeviceId = row.GetGuid(offset + 1),
            DeletedAt = row.NullableUtcOffset(offset + 2),
            IntegrityHash = row.Blob(offset + 3),
            IsDeleted = row.GetBoolean(offset + 4),
            IsSyncOn = row.GetBoolean(offset + 5),
            LastModifiedAt = row.UtcOffset(offset + 6),
            ModelId = row.GetGuid(offset + 7)
        };
        link.VerifyIntegrity();
        return link;
    }


    internal static LocalUserDevice ReadLocalUserDevice(SqliteDataReader row)
    {
        var link = new LocalUserDevice
        {
            UserId = row.GetGuid(0),
            LocalDeviceIdentityId = row.GetGuid(1),
            IntegrityHash = row.Blob(2),
            IsSyncOn = row.GetBoolean(3)
        };
        link.VerifyIntegrity();
        return link;
    }


    internal static LocalDeviceIdentity ReadDeviceIdentity(SqliteDataReader row, int offset) => new()
    {
        Id = row.GetGuid(offset),
        AgreementPrivateKeyBlob = row.Blob(offset + 1),
        CreatedAt = row.UtcOffset(offset + 2),
        DeviceType = (DeviceType)row.GetByte(offset + 3),
        IntegrityHash = row.Blob(offset + 4),
        IsSyncOn = row.GetBoolean(offset + 5),
        OriginInstanceId = row.GetGuid(offset + 6),
        PFXCertificate = row.Blob(offset + 7),
        SignPrivateKeyBlob = row.Blob(offset + 8)
    };


    internal static SyncItem ReadSyncItem(SqliteDataReader row, int offset) => new()
    {
        Id = row.GetGuid(offset),
        ModelId = row.GetGuid(offset + 1),
        ModelType = (SyncModelType)row.GetByte(offset + 2),
        ChangeType = (SyncChangeType)row.GetByte(offset + 3),
        ChangedAtTs = row.GetInt64(offset + 4)
    };


    internal static User ReadUser(SqliteDataReader row) => new()
    {
        UId = row.GetGuid(0),
        EncryptedGeneralUserDataPayload = row.Blob(1),
        EncryptedPayload = row.Blob(2),
        EncryptedUserDevicesDataPayload = row.Blob(3),
        EncryptedUserPasswordsDataPayload = row.Blob(4),
        GeneralDataVersionLogicalCounter = row.GetInt64(5),
        GeneralDataVersionOriginDeviceId = row.GetGuid(6),
        GeneralDataVersionOriginInstanceId = row.GetGuid(7),
        GeneralDataVersionPhysicalTimeUnixMilliseconds = row.GetInt64(8),
        GeneralUserDataLastModifiedAt = row.UtcOffset(9),
        IntegrityHash = row.Blob(10),
        KeyEpoch = row.GetInt64(11),
        LastModifiedAt = row.UtcOffset(12),
        MembershipEpoch = row.GetInt64(13),
        PasswordSalt = row.Blob(14),
        SavedKey = row.IsDBNull(15) ? null : row.Blob(15),
        UserDataLastModifiedAt = row.UtcOffset(16),
        UserDevicesDataLastModifiedAt = row.UtcOffset(17),
        UserPasswordsDataLastModifiedAt = row.UtcOffset(18),
        UsernameHash = row.Blob(19),
        UsernameSalt = row.Blob(20)
    };


    internal static UserRevisionKnowledge ReadUserRevisionKnowledge(SqliteDataReader row) => new()
    {
        UserId = row.GetGuid(0),
        OriginDeviceId = row.GetGuid(1),
        OriginInstanceId = row.GetGuid(2),
        UserKeyEpoch = row.GetInt64(3),
        HighestMergedRevision = row.GetInt64(4),
        HighestStoredRevision = row.GetInt64(5),
        HighestStoredSnapshotHash = row.Blob(6),
        LastUpdatedAtUtc = row.UtcOffset(7)
    };
}
