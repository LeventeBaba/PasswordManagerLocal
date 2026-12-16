using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Utils;

namespace PasswordManagerLocal.Common.Backend.Internal.Devices;

internal static class DetachedDeviceCopy
{
    internal static Device Create(Device source)
    {
        var target = new Device { Id = source.Id };
        CopyFields(source, target);
        return target;
    }


    internal static void CopyFields(Device source, Device target)
    {
        target.PublicKey = source.PublicKey.ToArray();
        target.SignPublicKey = source.SignPublicKey.ToArray();
        target.SignPublicKeyHash = source.SignPublicKeyHash.ToArray();
        target.TlsCertFingerprint = source.TlsCertFingerprint;
        target.DeviceType = source.DeviceType;
        target.LastKnownHash = source.LastKnownHash.ToArray();
        target.LastSync = UtcDateTimeUtil.ToUtc(source.LastSync);
        target.LastSeen = UtcDateTimeUtil.ToUtc(source.LastSeen);
        target.IsTrusted = source.IsTrusted;
        target.IsBlocked = source.IsBlocked;
        target.BlockedReason = source.BlockedReason;
        target.BlockedAt = UtcDateTimeUtil.ToUtc(source.BlockedAt);
        target.InvalidSyncAttemptCount = source.InvalidSyncAttemptCount;
        target.LastInvalidSyncAttemptAt = UtcDateTimeUtil.ToUtc(source.LastInvalidSyncAttemptAt);
        target.LastModifiedAt = UtcDateTimeUtil.ToUtc(source.LastModifiedAt);
        target.IntegrityHash = source.IntegrityHash.ToArray();
    }
}
