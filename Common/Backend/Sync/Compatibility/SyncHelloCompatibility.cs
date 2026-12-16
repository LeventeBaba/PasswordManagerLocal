using PasswordManagerLocal.Common.Backend.Constants;

namespace PasswordManagerLocal.Common.Backend.Sync.Compatibility;

internal static class SyncHelloCompatibility
{
    // These values are used only to identify an unchanged production v1.0 peer.
    // No sync payload may be sent on that diagnostic connection.
    internal const int V1_0DatabaseVersion = 12;
    internal const int V1_0ProtocolVersion = 14;

    internal static DeviceSyncCompatibility Classify(int peerDatabaseVersion, int peerProtocolVersion)
    {
        var database = peerDatabaseVersion.CompareTo(DatabaseConstants.CurrentDbVersion);
        var protocol = peerProtocolVersion.CompareTo(SyncConstants.SyncProtocolVersion);
        if (database == 0 && protocol == 0)
            return DeviceSyncCompatibility.None;
        if (database <= 0 && protocol <= 0 && (database < 0 || protocol < 0))
            return DeviceSyncCompatibility.RemoteUpdateRequired;
        if (database >= 0 && protocol >= 0 && (database > 0 || protocol > 0))
            return DeviceSyncCompatibility.LocalUpdateRequired;
        return DeviceSyncCompatibility.VersionsDiffer;
    }


    internal static bool IsUnspecifiedRejection(HelloReply reply) =>
        !reply.Ok && !reply.SyncAvailable && !reply.IncompatibleVersion &&
        reply.ProtocolVersion == 0 && reply.DatabaseVersion == 0 &&
        string.IsNullOrEmpty(reply.DeviceId) && reply.SignPub.IsEmpty;
}
