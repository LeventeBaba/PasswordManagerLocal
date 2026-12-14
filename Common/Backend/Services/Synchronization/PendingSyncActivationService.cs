using PasswordManagerLocal.Common.Backend.Abstractions.Sync.Discovery;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Sync.Discovery;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Devices;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Internal.Devices;

namespace PasswordManagerLocal.Common.Backend.Services.Synchronization;

/// <summary>
/// Publishes pending remote-device identities for discovery and starts delivery through registered endpoints.
/// </summary>
public sealed class PendingSyncActivationService : IPendingSyncActivationService
{
    private readonly IDeviceRepository _devices;
    private readonly ISyncDeviceIdentityService _syncDeviceIdentities;
    private readonly IDiscoveredDeviceEndpointRegistry _endpointRegistry;
    private readonly IDeviceSyncTaskService _deviceSyncTasks;
    private readonly IDeviceIdentityService _identity;
    private readonly ILocalDeviceMatcherService _localDevices;
    private readonly IUserControlOperationRepository? _operations;
    private readonly IUserMembershipAuthorizationRepository? _membership;

    private readonly IRevocationDeliveryService? _revocationDelivery;

    public PendingSyncActivationService(
        IDeviceRepository devices,
        ISyncDeviceIdentityService syncDeviceIdentities,
        IDiscoveredDeviceEndpointRegistry endpointRegistry,
        IDeviceSyncTaskService deviceSyncTasks,
        IDeviceIdentityService identity,
        ILocalDeviceMatcherService localDevices,
        IUserControlOperationRepository? operations = null,
        IUserMembershipAuthorizationRepository? membership = null,
        IRevocationDeliveryService? revocationDelivery = null)
    {
        _revocationDelivery = revocationDelivery;
        _devices = devices;
        _syncDeviceIdentities = syncDeviceIdentities;
        _endpointRegistry = endpointRegistry;
        _deviceSyncTasks = deviceSyncTasks;
        _identity = identity;
        _localDevices = localDevices;
        _operations = operations;
        _membership = membership;
    }




    public async Task ActivatePendingAsync(CancellationToken ct = default)
    {
        var pendingDevices = await _devices.ListDevicesNeedingSyncAsync(ct);
        if (_operations is null || _membership is null)
        {
            ActivateDevices(pendingDevices);
            return;
        }

        var revokedUserIds = _revocationDelivery is null ? Array.Empty<Guid>() : await _revocationDelivery.ListPendingUserIdsAsync(ct);
        var historicalDeviceIds = await _membership.ListDeviceIdsForUsersAsync(revokedUserIds, ct);
        var relayDevices = await _devices.ListByIdsAsync(historicalDeviceIds, ct);
        ActivateDevices(pendingDevices.Concat(relayDevices).DistinctBy(device => device.Id).ToList());
    }


    public void ActivateDevices(IReadOnlyList<Device> devices)
    {
        if (devices.Count == 0)
            return;

        if (!_identity.IsSyncOn)
        {
            foreach (var device in devices)
                RemoveDiscoveryState(device);

            return;
        }

        foreach (var device in devices)
        {
            if (CanActivate(device))
            {
                _syncDeviceIdentities.TryAdd(device);
                TryStartCachedEndpointSync(device);
            }
            else
            {
                RemoveDiscoveryState(device);
            }
        }
    }


    private void TryStartCachedEndpointSync(Device device)
    {
        if (!_identity.IsSyncOn)
            return;

        if (!_endpointRegistry.TryGetByFingerprint(device.TlsCertFingerprint, out var endpoint) || endpoint is null)
            return;

        _deviceSyncTasks.TryStart(endpoint, device);
    }


    private bool CanActivate(Device device) =>
        device.IsTrusted &&
        !device.IsBlocked &&
        device.PublicKey.Length != 0 &&
        device.SignPublicKey.Length != 0 &&
        !string.IsNullOrWhiteSpace(device.TlsCertFingerprint) &&
        !_localDevices.IsLocalDevice(device);


    private void RemoveDiscoveryState(Device device)
    {
        _syncDeviceIdentities.TryRemove(device);
        _endpointRegistry.TryRemove(device.TlsCertFingerprint);
    }
}
