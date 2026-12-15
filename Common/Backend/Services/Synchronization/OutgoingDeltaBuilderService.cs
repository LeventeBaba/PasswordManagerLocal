using Microsoft.Extensions.DependencyInjection;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using PasswordManagerLocal.Common.Backend.Constants;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Sync;
using System.Text.Json;

using PasswordManagerLocal.Common.Backend.Utils;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Devices;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Internal.Serialization;
using PasswordManagerLocal.Common.Backend.Sync.ControlOperations;
using PasswordManagerLocal.Common.Backend.Sync.Snapshots;

namespace PasswordManagerLocal.Common.Backend.Services.Synchronization;

public sealed class OutgoingDeltaBuilderService : IOutgoingDeltaBuilderService
{
    private readonly IUserRepository _users;
    private readonly IDeviceRepository _devices;
    private readonly IUserDeviceRepository _userDevices;
    private readonly ISyncRouteRepository _syncRoutes;
    private readonly IDeviceIdentityService _identity;
    private readonly IUserSnapshotPublisherService _snapshotPublisher;
    private readonly IUserMembershipAuthorizationService _membershipAuthorization;
    private readonly IUserLifecycleCoordinator? _lifecycle;
    private readonly IServiceScopeFactory? _scopes;
    private readonly IRevocationReceiptRepository? _revocationEvidence;
    private readonly ICriticalControlIngressStore? _criticalIngress;

    public OutgoingDeltaBuilderService(
        IUserRepository users,
        IDeviceRepository devices,
        IUserDeviceRepository userDevices,
        ISyncRouteRepository syncRoutes,
        IDeviceIdentityService identity,
        IUserSnapshotPublisherService snapshotPublisher,
        IUserMembershipAuthorizationService membershipAuthorization,
        IUserLifecycleCoordinator? lifecycle = null,
        IServiceScopeFactory? scopes = null,
        IRevocationReceiptRepository? revocationEvidence = null, ICriticalControlIngressStore? criticalIngress = null)
    {
        _revocationEvidence = revocationEvidence;
        _criticalIngress = criticalIngress;
        _lifecycle = lifecycle;
        _scopes = scopes;
        _users = users;
        _devices = devices;
        _userDevices = userDevices;
        _syncRoutes = syncRoutes;
        _identity = identity;
        _snapshotPublisher = snapshotPublisher;
        _membershipAuthorization = membershipAuthorization;
    }




    public Task<NetworkDelta> BuildAsync(SyncItem item, Device device, CancellationToken ct = default)
    {
        if (_scopes is null)
            return BuildCoreAsync(item, device, ct);

        // Canonical reads and local publication must share the same lifecycle
        // ownership. The queue worker's retained context must not reuse publication
        // state or checkpoints loaded before another local/remote write committed.
        if (_lifecycle is not null && item.ModelType == SyncModelType.User && item.ModelId != Guid.Empty)
            return _lifecycle.ExecuteAsync(item.ModelId,
                token => BuildInFreshScopeAsync(item, device, token), ct);

        return BuildInFreshScopeAsync(item, device, ct);
    }


    private async Task<NetworkDelta> BuildInFreshScopeAsync(SyncItem item, Device device, CancellationToken ct)
    {
        using var scope = _scopes!.CreateScope();
        var service = (OutgoingDeltaBuilderService)scope.ServiceProvider.GetRequiredService<IOutgoingDeltaBuilderService>();
        return await service.BuildCoreAsync(item, device, ct);
    }


    private async Task<NetworkDelta> BuildCoreAsync(SyncItem item, Device device, CancellationToken ct)
    {
        if (item.ModelType == SyncModelType.User) _criticalIngress?.ThrowIfSuspended(item.ModelId);
        ValidateTargetDevice(device);
        var timestamp = item.ChangedAtTs > 0
            ? item.ChangedAtTs
            : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var payload = await BuildPayloadAsync(item, device.Id, timestamp, ct);
        return BuildEncryptedDelta(payload, device, timestamp);
    }


    public async Task<NetworkDelta> BuildUserSnapshotRelayAsync(
        UserSyncSnapshot snapshot,
        Device device,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(snapshot);
        _criticalIngress?.ThrowIfSuspended(snapshot.UserId);
        ValidateTargetDevice(device);

        if (snapshot.Status is not (UserSyncSnapshotStatus.Pending or UserSyncSnapshotStatus.LocalPublished or UserSyncSnapshotStatus.MergedReceipt))
            throw new InvalidOperationException("Only pending, locally published, or merged-receipt user snapshots can be relayed.");

        var envelope = DeserializeSnapshot(snapshot);
        if (envelope.UserId != snapshot.UserId ||
            envelope.OriginDeviceId != snapshot.OriginDeviceId ||
            envelope.OriginInstanceId != snapshot.OriginInstanceId ||
            envelope.OriginRevision != snapshot.OriginRevision ||
            envelope.UserKeyEpoch != snapshot.UserKeyEpoch ||
            envelope.MembershipEpoch != snapshot.MembershipEpoch ||
            !Hashing.Verify(envelope.SnapshotHash, snapshot.SnapshotHash))
        {
            throw new InvalidDataException("Stored user snapshot metadata does not match its immutable envelope.");
        }

        await _membershipAuthorization.VerifySnapshotAuthorAsync(envelope, ct);

        var payload = new SyncDeltaPayload
        {
            ModelId = envelope.UserId,
            ModelType = SyncModelType.User,
            ChangeType = SyncChangeType.Updated,
            UserSnapshot = envelope
        };
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return BuildEncryptedDelta(payload, device, timestamp);
    }


    public async Task<NetworkDelta> BuildUserControlOperationRelayAsync(
        UserControlOperation operation,
        Device device,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(operation);
        ValidateTargetDevice(device, allowControlWhileIdle: true);

        if (operation.Status is UserControlOperationStatus.Rejected or UserControlOperationStatus.Quarantined)
            throw new InvalidOperationException("Rejected or quarantined control operations are not relayable.");

        var envelope = UserControlOperationEnvelopeUtil.Deserialize(operation.EnvelopePayload);
        if (envelope.OperationId != operation.OperationId ||
            envelope.UserId != operation.UserId ||
            envelope.OriginDeviceId != operation.OriginDeviceId ||
            envelope.OriginInstanceId != operation.OriginInstanceId ||
            envelope.OriginSequence != operation.OriginSequence ||
            !Hashing.Verify(envelope.OperationHash, operation.OperationHash))
        {
            throw new InvalidDataException("Stored control-operation metadata does not match its immutable envelope.");
        }

        if (_criticalIngress?.IsSuspended(envelope.UserId) == true && envelope.OperationType is not
            (UserControlOperationType.DeviceRemoval or UserControlOperationType.AccountDeletion) &&
            !await _criticalIngress.CanApplyPredecessorAsync(envelope, ct))
            throw new PasswordManagerLocal.Common.Contracts.Exceptions.PendingSecurityOperationException();
        await _membershipAuthorization.VerifyControlAuthorAsync(envelope, ct);

        // A relay may have reconstructed public proof prefixes from retained Applied
        // transitions after receiving an envelope whose auxiliary list was incomplete.
        // Export those independently verified proofs without changing the signed core.
        if (_revocationEvidence is not null && envelope.OperationType is
            UserControlOperationType.DeviceRemoval or UserControlOperationType.AccountDeletion)
        {
            var evidence = await _revocationEvidence.GetEvidenceAsync(envelope.OperationId, ct);
            if (evidence is not null && evidence.UserId == envelope.UserId &&
                Hashing.Verify(evidence.OperationHash, envelope.OperationHash))
            {
                if (evidence.MembershipProofPayload.Length > SyncConstants.MaxIncomingDeltaTotalBytesPerCall)
                    throw new InvalidDataException("The retained membership proof safety limit was reached.");
                var candidate = UserControlOperationEnvelopeUtil.CopyCoreProof(envelope);
                candidate.RevocationHistoryProofs.AddRange(JsonSerializer.Deserialize(evidence.MembershipProofPayload,
                    BackendJsonSerializerContext.Default.RevocationHistoryProofEnvelopes) ?? []);
                envelope = RevocationDeliveryHistoryUtil.MergeProofs(envelope, candidate);
            }
        }

        var payload = new SyncDeltaPayload
        {
            ModelId = envelope.UserId,
            ModelType = SyncModelType.User,
            ChangeType = SyncChangeType.Updated,
            UserControlOperation = envelope
        };
        return BuildEncryptedDelta(payload, device, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }


    private NetworkDelta BuildEncryptedDelta(SyncDeltaPayload payload, Device device, long timestamp)
    {
        SyncCryptoUtil.ValidatePayloadIntegrity(payload, timestamp);
        UtcDateTimeUtil.NormalizeObjectGraph(payload, BackendJsonSerializerContext.Default.SyncDeltaPayload);

        var plaintextPayload = JsonSerializer.SerializeToUtf8Bytes(
            payload,
            BackendJsonSerializerContext.Default.SyncDeltaPayload);
        try
        {
            if (plaintextPayload.Length == 0 || plaintextPayload.Length > SyncConstants.MaxIncomingDeltaPayloadBytes)
                throw new InvalidDataException("Outgoing delta payload size is invalid.");

            var networkDelta = new NetworkDelta
            {
                Entity = BuildEntityName(payload),
                Ts = timestamp,
                DeviceId = _identity.DeviceIdHex,
                SignPub = _identity.SignPublicKey,
                RecipientDeviceId = device.Id.ToString("N"),
                EncryptionVersion = SyncConstants.SyncDeltaEncryptionVersion,
                PayloadHash = Hashing.SHA256Hash(plaintextPayload)
            };

            if (payload.UserSnapshot is not null)
            {
                networkDelta.SnapshotUserId = payload.UserSnapshot.UserId;
                networkDelta.SnapshotOriginDeviceId = payload.UserSnapshot.OriginDeviceId;
                networkDelta.SnapshotOriginInstanceId = payload.UserSnapshot.OriginInstanceId;
                networkDelta.SnapshotOriginRevision = payload.UserSnapshot.OriginRevision;
                networkDelta.SnapshotHash = payload.UserSnapshot.SnapshotHash.ToArray();
            }

            if (payload.UserControlOperation is not null)
            {
                networkDelta.ControlOperationId = payload.UserControlOperation.OperationId;
                networkDelta.ControlOperationUserId = payload.UserControlOperation.UserId;
                networkDelta.ControlOperationOriginDeviceId = payload.UserControlOperation.OriginDeviceId;
                networkDelta.ControlOperationOriginInstanceId = payload.UserControlOperation.OriginInstanceId;
                networkDelta.ControlOperationOriginSequence = payload.UserControlOperation.OriginSequence;
                networkDelta.ControlOperationHash = payload.UserControlOperation.OperationHash.ToArray();
            }

            var associatedData = SyncCryptoUtil.BuildAssociatedData(networkDelta);
            networkDelta.Payload = _identity.EncryptForDevice(
                plaintextPayload,
                device.PublicKey,
                associatedData,
                out var ephemeralPublicKey,
                out var nonce,
                out var tag);
            networkDelta.EphemeralPublicKey = ephemeralPublicKey;
            networkDelta.Nonce = nonce;
            networkDelta.Tag = tag;

            NetDeltaSigner.FillSignature(networkDelta, _identity);
            return networkDelta;
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(plaintextPayload);
        }
    }


    private void ValidateTargetDevice(Device device, bool allowControlWhileIdle = false)
    {
        if (!_identity.IsSyncOn && !allowControlWhileIdle)
            throw new InvalidOperationException("Local synchronization is disabled.");
        if (device.Id == Guid.Empty)
            throw new InvalidOperationException("Target device is invalid.");
        if (device.PublicKey.Length == 0)
            throw new InvalidOperationException("Target device agreement key is missing.");
        if (!device.IsTrusted)
            throw new InvalidOperationException("Target device is not trusted.");
        if (device.IsBlocked)
            throw new InvalidOperationException("Target device is blocked.");
        if (IsLocalDevice(device))
            throw new InvalidOperationException("The local device cannot be a synchronization target.");
    }


    private async Task<SyncDeltaPayload> BuildPayloadAsync(SyncItem item, Guid targetDeviceId, long timestamp, CancellationToken ct)
    {
        if (!Enum.IsDefined(item.ModelType))
            throw new InvalidOperationException("Synchronization model type is invalid.");

        if (item.ModelType == SyncModelType.User && item.ChangeType == SyncChangeType.Deleted)
            throw new InvalidOperationException("Generic user-deletion deltas are disabled; relay the signed AccountDeletion control operation.");

        var payload = new SyncDeltaPayload
        {
            ModelId = item.ModelId,
            ModelType = item.ModelType,
            ChangeType = item.ChangeType
        };

        if (item.ModelType == SyncModelType.UserDevice)
        {
            var userDevice = await _userDevices.GetByModelIdAsync(item.ModelId, ct);
            if (userDevice is null)
                throw new InvalidOperationException("User device sync source was not found.");

            payload.UserDevice = CreateUserDevicePayload(userDevice);
            return payload;
        }

        if (item.ChangeType == SyncChangeType.Deleted)
            return payload;

        if (item.ModelType == SyncModelType.User)
        {
            var user = await _users.GetDetachedByIdWithRelationsAsync(item.ModelId, ct);
            if (user is null)
                throw new InvalidOperationException("User sync source was not found.");

            var snapshot = await _snapshotPublisher.GetOrCreateAsync(user, ct);
            payload.UserSnapshot = DeserializeSnapshot(snapshot);
            return payload;
        }

        if (item.ModelType == SyncModelType.Device)
        {
            var sourceDevice = await _devices.GetDetachedByIdWithUserDevicesAsync(item.ModelId, ct);
            if (sourceDevice is null)
                throw new InvalidOperationException("Device sync source was not found.");

            if (IsLocalDevice(sourceDevice))
                throw new InvalidOperationException("The local device cannot be synchronized as a stored device.");

            payload.Device = await CreateDevicePayloadAsync(sourceDevice, targetDeviceId, timestamp, ct);
            return payload;
        }

        throw new InvalidOperationException("Unknown sync model type.");
    }


    private UserSnapshotEnvelope DeserializeSnapshot(UserSyncSnapshot snapshot)
    {
        var envelope = JsonSerializer.Deserialize(
            snapshot.EnvelopePayload,
            BackendJsonSerializerContext.Default.UserSnapshotEnvelope)
            ?? throw new InvalidDataException("Stored local user snapshot is invalid.");
        UserSnapshotEnvelopeUtil.ValidateStructureAndHash(envelope);
        return envelope;
    }


    private async Task<DeviceSyncPayload> CreateDevicePayloadAsync(Device device, Guid targetDeviceId, long timestamp, CancellationToken ct)
    {
        foreach (var link in device.UserDevices)
            link.VerifyIntegrity();

        var candidateUserIds = device.UserDevices
            .Where(link => !link.IsDeleted && link.IsSyncOn)
            .Select(link => link.UserId)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();
        var userIds = await _syncRoutes.ListEligibleUserIdsAsync(candidateUserIds, targetDeviceId, ct);

        var payload = new DeviceSyncPayload
        {
            Id = device.Id,
            PublicKey = device.PublicKey,
            SignPublicKey = device.SignPublicKey,
            TlsCertFingerprint = device.TlsCertFingerprint,
            DeviceType = device.DeviceType,
            LastKnownHash = device.LastKnownHash,
            LastSync = UtcDateTimeUtil.ToUtc(device.LastSync),
            LastSeen = UtcDateTimeUtil.ToUtc(device.LastSeen),
            IsTrusted = device.IsTrusted,
            IsBlocked = device.IsBlocked,
            BlockedReason = device.BlockedReason,
            BlockedAt = UtcDateTimeUtil.ToUtc(device.BlockedAt),
            InvalidSyncAttemptCount = device.InvalidSyncAttemptCount,
            LastInvalidSyncAttemptAt = UtcDateTimeUtil.ToUtc(device.LastInvalidSyncAttemptAt),
            UserIds = userIds.ToList()
        };

        payload.IntegrityHash = SyncCryptoUtil.CalculateDeviceHash(payload, timestamp);
        return payload;
    }


    private UserDeviceSyncPayload CreateUserDevicePayload(UserDevice userDevice)
    {
        userDevice.VerifyIntegrity();
        return new UserDeviceSyncPayload
        {
            UserId = userDevice.UserId,
            DeviceId = userDevice.DeviceId,
            IsSyncOn = userDevice.IsSyncOn,
            IsDeleted = userDevice.IsDeleted,
            DeletedAt = UtcDateTimeUtil.ToUtc(userDevice.DeletedAt),
            IntegrityHash = userDevice.IntegrityHash.ToArray()
        };
    }


    private bool IsLocalDevice(Device device) =>
        device.Id == _identity.LocalDeviceId ||
        device.SignPublicKey.SequenceEqual(_identity.SignPublicKey) ||
        string.Equals(FingerprintUtil.NormalizeOrEmpty(device.TlsCertFingerprint), FingerprintUtil.NormalizeOrEmpty(_identity.FingerprintHex), StringComparison.OrdinalIgnoreCase);


    private string BuildEntityName(SyncDeltaPayload payload) =>
        $"{payload.ModelType}:{payload.ChangeType}:{payload.ModelId:N}";
}
