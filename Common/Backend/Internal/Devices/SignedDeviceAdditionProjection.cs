using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Utils;
using PasswordManagerLocal.Common.Backend.Sync.ControlOperations;

namespace PasswordManagerLocal.Common.Backend.Internal.Devices;

internal sealed class SignedDeviceAdditionProjection(IDeviceRepository devices, IUserDeviceRepository userDevices)
{
    public async Task ApplyAsync(
        DeviceAdditionPayload payload,
        DateTimeOffset addedAtUtc,
        bool updateLastSeen,
        CancellationToken ct)
    {
        if (addedAtUtc == default)
            throw new InvalidDataException("The authoritative device-addition timestamp is missing.");
        addedAtUtc = UtcDateTimeUtil.ToUtc(addedAtUtc);

        var device = await devices.GetByIdAsync(payload.NewDeviceId, ct);
        var isNew = device is null;
        if (device is not null &&
            (!device.PublicKey.SequenceEqual(payload.AgreementPublicKey) ||
             !device.SignPublicKey.SequenceEqual(payload.SignPublicKey) ||
             !string.Equals(SyncIdentityUtil.NormalizeFingerprint(device.TlsCertFingerprint), SyncIdentityUtil.NormalizeFingerprint(payload.TlsCertFingerprint), StringComparison.OrdinalIgnoreCase) ||
             device.DeviceType != payload.DeviceType) &&
            await userDevices.HasAnyActiveLinkForDeviceAsync(payload.NewDeviceId, ct))
        {
            throw new InvalidDataException("The signed addition conflicts with an identity still used by an active membership link.");
        }
        device ??= new Device { Id = payload.NewDeviceId };
        device.PublicKey = payload.AgreementPublicKey.ToArray();
        device.SignPublicKey = payload.SignPublicKey.ToArray();
        device.TlsCertFingerprint = SyncIdentityUtil.NormalizeFingerprint(payload.TlsCertFingerprint);
        device.DeviceType = payload.DeviceType;
        device.IsTrusted = true;
        device.IsBlocked = false;
        device.BlockedReason = null;
        device.BlockedAt = null;
        if (updateLastSeen)
            device.LastSeen = DateTime.UtcNow;
        device.LastModifiedAt = addedAtUtc;
        device.GenerateIntegrityHash();
        if (isNew)
            await devices.AddAsync(device, ct);
        else
            devices.Update(device);

        var link = await userDevices.GetAsync(payload.UserId, payload.NewDeviceId, ct);
        if (link is null)
        {
            link = new UserDevice
            {
                UserId = payload.UserId,
                DeviceId = payload.NewDeviceId,
                IsSyncOn = true,
                IsDeleted = false,
                LastModifiedAt = addedAtUtc
            };
            await userDevices.AddAsync(link, ct);
        }
        else
        {
            link.IsDeleted = false;
            link.DeletedAt = null;
            link.IsSyncOn = true;
            link.LastModifiedAt = addedAtUtc;
            userDevices.Update(link);
        }
    }
}
