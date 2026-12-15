using PasswordManagerLocal.Common.Contracts.Models.Notifications;

namespace PasswordManagerLocal.Common.Backend.Sync.Presence;

internal sealed class DevicePresenceRegistryEntry
{
    public bool IsOnline { get; set; }
    public DateTimeOffset? LastAuthenticatedAt { get; set; }
    public DevicePresenceObservationSource? LastObservationSource { get; set; }
    public int ConsecutiveFailures { get; set; }
    public string? EndpointKey { get; set; }
    public DeviceSyncCompatibility SyncCompatibility { get; set; }
}
