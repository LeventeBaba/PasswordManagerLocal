using Microsoft.Extensions.DependencyInjection;
using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Constants;
using PasswordManagerLocal.Common.Backend.Diagnostics;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Utils;
using System.Text.Json;

using PasswordManagerLocal.Common.Backend.Internal.Enrollment;

using PasswordManagerLocal.Common.Backend.Sync.Enrollment;

namespace PasswordManagerLocal.Common.Backend.Services;

/// <summary>
/// Validates an authoritative enrollment graph before persistence, preserves the target installation's
/// local identity, and imports immutable control/snapshot evidence transactionally.
/// </summary>
public sealed class DeviceEnrollmentSnapshotImporterService : IDeviceEnrollmentSnapshotImporterService
{
    private readonly IDeviceIdentityService _identity;
    private readonly IDeviceEnrollmentLocalLinkService _localLinks;

    public DeviceEnrollmentSnapshotImporterService(
        IDeviceIdentityService identity,
        IDeviceEnrollmentLocalLinkService localLinks)
    {
        _identity = identity;
        _localLinks = localLinks;
    }

    public async Task ImportAsync(IServiceProvider services, DeviceEnrollmentSnapshot snapshot, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.PayloadVersion != Constants.SyncConstants.DeviceEnrollmentPayloadVersion)
            throw new InvalidDataException("The enrollment payload version is invalid.");
        var deletionBarriers = services.GetRequiredService<IDeletedUserBarrierRepository>();
        if (snapshot.PrimaryUserId != Guid.Empty && await deletionBarriers.ExistsAsync(snapshot.PrimaryUserId, ct))
            throw new InvalidDataException("Enrollment cannot import a permanently deleted account identity.");

        var validated = ValidateCompleteGraph(snapshot);

        var devices = services.GetRequiredService<IDeviceRepository>();
        var users = services.GetRequiredService<IUserRepository>();
        var userDevices = services.GetRequiredService<IUserDeviceRepository>();
        var localUserDevices = services.GetRequiredService<ILocalUserDeviceRepository>();
        var authorizations = services.GetRequiredService<IUserMembershipAuthorizationRepository>();
        var cutoffs = services.GetRequiredService<IUserOriginRemovalCutoffRepository>();
        var operations = services.GetRequiredService<IUserControlOperationRepository>();
        var controlStates = services.GetRequiredService<IUserControlStateRepository>();
        var revisionKnowledge = services.GetRequiredService<IUserRevisionKnowledgeRepository>();
        var pendingSnapshots = services.GetRequiredService<IUserSyncSnapshotRepository>();
        var syncStates = services.GetRequiredService<IUserSyncStateRepository>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var syncIdentities = services.GetRequiredService<ISyncDeviceIdentityService>();
        var loginIdentities = services.GetRequiredService<IUserLoginIdentityProjectionService>();
        var canonicalHealth = services.GetRequiredService<IUserCanonicalHealthService>();
        var versionClock = services.GetRequiredService<ISyncVersionClockService>();

        var existingState = await controlStates.GetAsync(snapshot.PrimaryUserId, ct);
        if (existingState is not null)
        {
            if (existingState.AppliedKeyEpoch > validated.User.KeyEpoch ||
                existingState.AppliedMembershipEpoch > validated.User.MembershipEpoch)
                throw new InvalidDataException("The enrollment bootstrap is behind the locally retained control barrier.");
            if (existingState.HasConflict && !validated.ControlState.HasConflict)
                throw new InvalidDataException("The enrollment bootstrap cannot clear a locally retained control conflict.");
            if (existingState.HasConflict && validated.ControlState.HasConflict &&
                (!Nullable.Equals(existingState.ConflictingOperationId, validated.ControlState.ConflictingOperationId) ||
                 !HashesEqual(existingState.ConflictingOperationHash, validated.ControlState.ConflictingOperationHash)))
                throw new InvalidDataException("The enrollment bootstrap conflicts with the locally retained control quarantine.");
            if (existingState.LocalOriginInstanceId != Guid.Empty && existingState.LocalOriginInstanceId != _identity.OriginInstanceId)
                throw new InvalidDataException("The local control state belongs to a different installation origin.");
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            if (await deletionBarriers.ExistsAsync(snapshot.PrimaryUserId, ct))
                throw new InvalidDataException("Account deletion won the enrollment race before bootstrap persistence.");

            var existingUser = await users.GetByIdAsync(validated.User.UId, ct);
            if (existingUser is null && (await users.ListUserIdsAsync(ct)).Count >= DemoLimits.AccountsPerDevice)
            {
                throw new DeviceEnrollmentException(DeviceEnrollmentErrorCode.DemoAccountLimitReached,
                    $"The Demo supports up to {DemoLimits.AccountsPerDevice} accounts per device.");
            }

            var incomingActiveDevices = snapshot.MembershipAuthorizations
                .Where(row => row.IsActive)
                .Select(row => row.DeviceId)
                .ToHashSet();
            if (incomingActiveDevices.Count > DemoLimits.DevicesPerAccount)
            {
                var currentActiveDevices = (await authorizations.ListForUserAsync(validated.User.UId, ct))
                    .Where(row => row.IsActive)
                    .Select(row => row.DeviceId);
                if (!incomingActiveDevices.IsSubsetOf(currentActiveDevices))
                {
                    throw new DeviceEnrollmentException(DeviceEnrollmentErrorCode.DemoDeviceLimitReached,
                        $"The Demo supports up to {DemoLimits.DevicesPerAccount} devices per account.");
                }
            }

            await _localLinks.RemoveLocalDeviceRowsAsync(devices, ct);

            foreach (var deviceSnapshot in validated.CurrentRemoteDevices)
                await UpsertRemoteDeviceAsync(devices, userDevices, deviceSnapshot, ct);

            var user = existingUser ?? new User { UId = validated.User.UId };
            ApplyUser(validated.User, user);
            if (existingUser is null)
                await users.AddAsync(user, ct);
            else
                users.Update(user);

            await unitOfWork.FlushWritesAsync(ct);

            foreach (var row in snapshot.MembershipAuthorizations)
            {
                var existing = await authorizations.GetByIdAsync(row.AuthorizationId, ct);
                if (existing is null)
                {
                    await authorizations.AddAsync(ToAuthorization(row), ct);
                }
                else
                {
                    RequireSameAuthorization(existing, row);
                }
            }

            foreach (var row in snapshot.RemovalCutoffs)
            {
                var existing = await cutoffs.GetAsync(row.UserId, row.DeviceId, row.OriginInstanceId, row.UserKeyEpoch, ct);
                if (existing is null)
                    await cutoffs.AddAsync(ToCutoff(row), ct);
                else
                    RequireSameCutoff(existing, row);
            }

            foreach (var item in validated.ControlOperations)
            {
                var existing = await operations.GetByIdAsync(item.Envelope.OperationId, ct);
                if (existing is null)
                {
                    var row = UserControlOperationMapping.ToStoredOperation(
                        item.Envelope,
                        item.Snapshot.EnvelopePayload.ToArray(),
                        item.Snapshot.Status,
                        UtcDateTimeUtil.ToUtc(item.Snapshot.ReceivedAtUtc),
                        UtcDateTimeUtil.ToUtc(item.Snapshot.AppliedAtUtc));
                    row.StatusReason = item.Snapshot.StatusReason;
                    row.ConflictingOperationHash = item.Snapshot.ConflictingOperationHash?.ToArray();
                    await operations.AddAsync(row, ct);
                }
                else if (!Hashing.Verify(existing.OperationHash, item.Envelope.OperationHash) ||
                         !existing.EnvelopePayload.SequenceEqual(item.Snapshot.EnvelopePayload))
                {
                    throw new InvalidDataException("A locally retained control operation conflicts with the enrollment bootstrap.");
                }
            }

            var state = await controlStates.GetAsync(snapshot.PrimaryUserId, ct);
            if (state is null)
            {
                state = new UserControlState { UserId = snapshot.PrimaryUserId };
                await controlStates.AddAsync(state, ct);
            }
            state.LocalOriginInstanceId = _identity.OriginInstanceId;
            state.NextOriginSequence = Math.Max(1, state.NextOriginSequence);
            state.AppliedKeyEpoch = validated.ControlState.AppliedKeyEpoch;
            state.AppliedMembershipEpoch = validated.ControlState.AppliedMembershipEpoch;
            state.HasConflict = validated.ControlState.HasConflict;
            state.ConflictReason = validated.ControlState.ConflictReason;
            state.ConflictingOperationId = validated.ControlState.ConflictingOperationId;
            state.ConflictingOperationHash = validated.ControlState.ConflictingOperationHash?.ToArray();
            state.LastUpdatedAtUtc = DateTimeOffset.UtcNow;
            controlStates.Update(state);

            foreach (var row in snapshot.RevisionKnowledge)
            {
                var existing = await revisionKnowledge.GetAsync(row.UserId, row.OriginDeviceId, row.OriginInstanceId, row.UserKeyEpoch, ct);
                if (existing is null)
                {
                    await revisionKnowledge.AddAsync(new UserRevisionKnowledge
                    {
                        UserId = row.UserId,
                        OriginDeviceId = row.OriginDeviceId,
                        OriginInstanceId = row.OriginInstanceId,
                        UserKeyEpoch = row.UserKeyEpoch,
                        HighestStoredRevision = row.HighestStoredRevision,
                        HighestStoredSnapshotHash = row.HighestStoredSnapshotHash.ToArray(),
                        HighestMergedRevision = row.HighestMergedRevision,
                        LastUpdatedAtUtc = UtcDateTimeUtil.ToUtc(row.LastUpdatedAtUtc)
                    }, ct);
                }
                else
                {
                    if (existing.HighestStoredRevision > row.HighestStoredRevision || existing.HighestMergedRevision > row.HighestMergedRevision)
                        throw new InvalidDataException("The enrollment bootstrap would roll revision knowledge backward.");
                    if (existing.HighestStoredRevision == row.HighestStoredRevision &&
                        existing.HighestStoredRevision > 0 &&
                        !Hashing.Verify(existing.HighestStoredSnapshotHash, row.HighestStoredSnapshotHash))
                        throw new InvalidDataException("The enrollment bootstrap conflicts with locally retained exact revision knowledge.");
                    existing.HighestStoredRevision = row.HighestStoredRevision;
                    existing.HighestStoredSnapshotHash = row.HighestStoredSnapshotHash.ToArray();
                    existing.HighestMergedRevision = row.HighestMergedRevision;
                    existing.LastUpdatedAtUtc = UtcDateTimeUtil.ToUtc(row.LastUpdatedAtUtc);
                    revisionKnowledge.Update(existing);
                }
            }

            foreach (var item in validated.PendingSnapshots)
            {
                var envelope = item.Envelope;
                var existing = await pendingSnapshots.GetAsync(envelope.UserId, envelope.OriginDeviceId, envelope.OriginInstanceId, envelope.UserKeyEpoch, ct);
                if (existing is null)
                {
                    await pendingSnapshots.AddAsync(CreateSnapshotRow(item, envelope), ct);
                }
                else if (existing.OriginRevision > envelope.OriginRevision)
                {
                    throw new InvalidDataException("The enrollment bootstrap is behind a locally retained user snapshot.");
                }
                else if (existing.OriginRevision == envelope.OriginRevision)
                {
                    if (!Hashing.Verify(existing.SnapshotHash, envelope.SnapshotHash) ||
                        !existing.EnvelopePayload.SequenceEqual(item.Snapshot.EnvelopePayload))
                        throw new InvalidDataException("A locally retained user snapshot conflicts with the enrollment bootstrap.");
                }
                else
                {
                    if (existing.Status is UserSyncSnapshotStatus.IsolatedFork or UserSyncSnapshotStatus.RetiredForkEvidence)
                        throw new InvalidDataException("The enrollment bootstrap cannot overwrite locally retained snapshot quarantine evidence.");
                    CopySnapshotRow(CreateSnapshotRow(item, envelope), existing);
                    pendingSnapshots.Update(existing);
                }
            }

            var activeDeviceIds = snapshot.MembershipAuthorizations
                .Where(row => row.IsActive)
                .Select(row => row.DeviceId)
                .Distinct()
                .ToHashSet();
            var relationshipByDevice = snapshot.UserDevices.ToDictionary(row => row.DeviceId);
            var currentLinks = await userDevices.ListByUserAsync(snapshot.PrimaryUserId, ct);
            foreach (var current in currentLinks)
            {
                var shouldBeActive = current.DeviceId != _identity.LocalDeviceId && activeDeviceIds.Contains(current.DeviceId);
                if (shouldBeActive)
                {
                    var relationship = relationshipByDevice[current.DeviceId];
                    current.IsDeleted = false;
                    current.IsSyncOn = relationship.IsSyncOn;
                    current.DeletedAt = null;
                    current.LastModifiedAt = UtcDateTimeUtil.ToUtc(relationship.LastModifiedAt);
                }
                else
                {
                    current.IsDeleted = true;
                    current.IsSyncOn = false;
                    current.DeletedAt ??= DateTimeOffset.UtcNow;
                    current.LastModifiedAt = current.DeletedAt.Value;
                }
                userDevices.Update(current);
            }
            foreach (var deviceId in activeDeviceIds.Where(id => id != _identity.LocalDeviceId))
            {
                if (currentLinks.Any(link => link.DeviceId == deviceId))
                    continue;
                var relationship = relationshipByDevice[deviceId];
                await userDevices.AddAsync(new UserDevice
                {
                    UserId = snapshot.PrimaryUserId,
                    DeviceId = deviceId,
                    IsSyncOn = relationship.IsSyncOn,
                    IsDeleted = false,
                    DeletedAt = null,
                    LastModifiedAt = UtcDateTimeUtil.ToUtc(relationship.LastModifiedAt)
                }, ct);
            }

            await _localLinks.EnsureLocalUserDeviceAsync(devices, localUserDevices, snapshot.PrimaryUserId, ct);

            var existingSyncState = await syncStates.GetAsync(snapshot.PrimaryUserId, ct);
            var syncState = existingSyncState ?? new UserSyncState { UserId = snapshot.PrimaryUserId, NextOriginRevision = 1 };
            if (syncState.LocalOriginInstanceId != Guid.Empty && syncState.LocalOriginInstanceId != _identity.OriginInstanceId)
                throw new InvalidDataException("The local snapshot state belongs to a different installation origin.");
            syncState.LocalOriginInstanceId = _identity.OriginInstanceId;
            syncState.NextOriginRevision = Math.Max(1, syncState.NextOriginRevision);
            syncState.LastPublishedContentHash = [];
            syncState.LastUpdatedAtUtc = DateTimeOffset.UtcNow;
            if (existingSyncState is null)
                await syncStates.AddAsync(syncState, ct);
            else
                syncStates.Update(syncState);

            // Enrollment has authenticated the complete canonical graph and bound it to this exact
            // installation identity. Create the installation-local signed checkpoint before exposing
            // the username projection. Normal synchronization can begin immediately after import;
            // without this checkpoint, an incoming snapshot/control operation could recalculate and
            // invalidate the projection before the user's first password login.
            await canonicalHealth.UpdateCheckpointAsync(user, ct);
            await loginIdentities.SetCanonicalAsync(user, validated.User.GeneralUserDataVersion, ct);
            await unitOfWork.FlushWritesAsync(ct);
            var receiptService = services.GetService<IRevocationReceiptService>();
            if (receiptService is not null)
                foreach (var operation in validated.ControlOperations.Where(o => o.Snapshot.Status == UserControlOperationStatus.Applied))
                    await receiptService.StageAppliedAsync(operation.Envelope, ct);
            await unitOfWork.FlushWritesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            unitOfWork.DiscardPendingWrites();
            throw;
        }

        try
        {
            versionClock.Observe(
                validated.PendingSnapshots
                    .Select(item => item.Envelope.User.GeneralUserDataVersion)
                    .Prepend(validated.User.GeneralUserDataVersion));

            foreach (var device in await devices.ListTrustedUnblockedAsync(CancellationToken.None))
                syncIdentities.TryAdd(device);
            await services.GetRequiredService<IPendingSyncActivationService>().ActivatePendingAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            // The committed queue remains discoverable for normal retry.
            BackendDebugLog.Error($"Enrollment was imported but refreshing sync state failed: {ex.Message}", ex);
        }
    }

    private ValidatedEnrollmentGraph ValidateCompleteGraph(DeviceEnrollmentSnapshot snapshot)
    {
        if (snapshot.PrimaryUserId == Guid.Empty || snapshot.TargetDeviceId != _identity.LocalDeviceId ||
            snapshot.TargetOriginInstanceId != _identity.OriginInstanceId)
            throw new InvalidDataException("The enrollment bootstrap does not target this exact local installation.");
        if (!Hashing.Verify(snapshot.TargetSignPublicKeyHash, Hashing.SHA256Hash(_identity.SignPublicKey)) ||
            !Hashing.Verify(snapshot.TargetAgreementPublicKeyHash, Hashing.SHA256Hash(_identity.AgreementPublicKey)) ||
            !string.Equals(SyncIdentityUtil.NormalizeFingerprint(snapshot.TargetTlsCertFingerprint), SyncIdentityUtil.NormalizeFingerprint(_identity.FingerprintHex), StringComparison.OrdinalIgnoreCase) ||
            snapshot.TargetDeviceType != _identity.DeviceType)
            throw new InvalidDataException("The enrollment bootstrap target cryptographic identity does not match this installation.");

        var userSnapshot = snapshot.Users.SingleOrDefault(row => row.UId == snapshot.PrimaryUserId)
            ?? throw new InvalidDataException("The enrollment bootstrap must contain exactly one primary user.");
        if (snapshot.MembershipAuthorizations.Count > TombstoneConstants.MaxMembershipHistoryRowsPerUser ||
            snapshot.RemovalCutoffs.Count > TombstoneConstants.MaxRemovalCutoffRowsPerUser ||
            snapshot.RevisionKnowledge.Count > TombstoneConstants.MaxRevisionKnowledgeRowsPerUser ||
            snapshot.PendingSnapshots.Count > TombstoneConstants.MaxCausalSnapshotEvidenceRowsPerUser)
        {
            throw new InvalidDataException("The enrollment causal-evidence baseline exceeds safe limits.");
        }
        if (snapshot.Users.Count(row => row.UId == snapshot.PrimaryUserId) != 1 || userSnapshot.KeyEpoch <= 0 || userSnapshot.MembershipEpoch <= 0)
            throw new InvalidDataException("The enrollment bootstrap contains invalid or default epochs.");
        VerifyUserSnapshot(userSnapshot);

        var authById = snapshot.MembershipAuthorizations.ToDictionary(row => row.AuthorizationId);
        if (authById.Count != snapshot.MembershipAuthorizations.Count || authById.Count == 0)
            throw new InvalidDataException("Membership authorization identifiers are missing or duplicated.");
        if (snapshot.MembershipAuthorizations
            .GroupBy(row => (row.UserId, row.DeviceId, row.OriginInstanceId))
            .Any(group => group.Count() != 1))
            throw new InvalidDataException("An installation origin cannot be authorized more than once, including after removal.");
        if (snapshot.MembershipAuthorizations.Where(row => row.IsActive)
            .GroupBy(row => (row.UserId, row.DeviceId))
            .Any(group => group.Count() != 1))
            throw new InvalidDataException("A physical device cannot have multiple active installation origins for one user.");
        foreach (var auth in snapshot.MembershipAuthorizations)
            ValidateAuthorization(auth, snapshot.PrimaryUserId);

        if (snapshot.UserDevices.Select(row => row.DeviceId).Distinct().Count() != snapshot.UserDevices.Count)
            throw new InvalidDataException("The enrollment bootstrap contains duplicate user-device relationships.");
        foreach (var relationship in snapshot.UserDevices)
            ValidateUserDeviceRelationship(relationship, snapshot.PrimaryUserId);
        var activeDeviceIds = snapshot.MembershipAuthorizations
            .Where(row => row.IsActive)
            .Select(row => row.DeviceId)
            .Distinct()
            .OrderBy(id => id)
            .ToArray();
        var relationshipDeviceIds = snapshot.UserDevices
            .Where(row => !row.IsDeleted)
            .Select(row => row.DeviceId)
            .Distinct()
            .OrderBy(id => id)
            .ToArray();
        if (!activeDeviceIds.SequenceEqual(relationshipDeviceIds))
            throw new InvalidDataException("The enrollment bootstrap user-device relationships do not match active membership.");

        var targetAuthorization = snapshot.MembershipAuthorizations.SingleOrDefault(row => row.IsActive && row.DeviceId == _identity.LocalDeviceId && row.OriginInstanceId == _identity.OriginInstanceId)
            ?? throw new InvalidDataException("The target installation has no active authoritative membership authorization.");
        if (!Hashing.Verify(targetAuthorization.SignPublicKeyHash, Hashing.SHA256Hash(_identity.SignPublicKey)) ||
            !Hashing.Verify(targetAuthorization.AgreementPublicKeyHash, Hashing.SHA256Hash(_identity.AgreementPublicKey)) ||
            !targetAuthorization.SignPublicKey.SequenceEqual(_identity.SignPublicKey) ||
            !string.Equals(SyncIdentityUtil.NormalizeFingerprint(targetAuthorization.TlsCertFingerprint), SyncIdentityUtil.NormalizeFingerprint(_identity.FingerprintHex), StringComparison.OrdinalIgnoreCase) ||
            targetAuthorization.DeviceType != _identity.DeviceType)
            throw new InvalidDataException("The target membership authorization does not bind this installation identity.");

        var cutoffByNamespace = snapshot.RemovalCutoffs.ToDictionary(row => (row.UserId, row.DeviceId, row.OriginInstanceId, row.UserKeyEpoch));
        if (cutoffByNamespace.Count != snapshot.RemovalCutoffs.Count)
            throw new InvalidDataException("The enrollment bootstrap contains duplicate removal cutoffs.");
        foreach (var cutoff in snapshot.RemovalCutoffs)
            ValidateCutoff(cutoff, authById);

        PasswordManagerLocal.Common.Backend.Sync.Tombstones.TombstoneGarbageCollectionRules.ValidateEvidenceStructure(
            userSnapshot.UId, userSnapshot.KeyEpoch, userSnapshot.MembershipEpoch,
            snapshot.MembershipAuthorizations.Select(ToAuthorization).ToArray(),
            snapshot.RemovalCutoffs.Select(ToCutoff).ToArray(), []);

        var controlItems = new List<ValidatedControlOperation>();
        // Legacy sources may still include rejected forensic rows. They carry no
        // bootstrap authority and must not be parsed, applied, or relayed here.
        foreach (var operationSnapshot in snapshot.ControlOperations.Where(operation => operation.Status != UserControlOperationStatus.Rejected))
        {
            var envelope = UserControlOperationEnvelopeUtil.Deserialize(operationSnapshot.EnvelopePayload);
            if (envelope.UserId != snapshot.PrimaryUserId)
                throw new InvalidDataException("A control operation belongs to another user.");
            var authorization = FindAuthorization(snapshot.MembershipAuthorizations, envelope.OriginDeviceId, envelope.OriginInstanceId, envelope.PreviousMembershipEpoch, envelope.PreviousKeyEpoch);
            UserControlOperationEnvelopeUtil.VerifyWithSigningKey(envelope, authorization.SignPublicKey);
            try
            {
                ValidateControlPayload(envelope, authById);
            }
            catch (InvalidDataException ex)
            {
                throw new InvalidDataException(
                    $"Enrollment history operation {envelope.OperationId} ({envelope.OperationType}) failed validation: {ex.Message}", ex);
            }
            if (envelope.OperationType == UserControlOperationType.AccountDeletion)
                throw new InvalidDataException("A deleted account identity cannot be imported through enrollment bootstrap.");
            if (!authorization.IsActive)
            {
                var cutoff = snapshot.RemovalCutoffs.FirstOrDefault(row => row.AuthorizationId == authorization.AuthorizationId && row.UserKeyEpoch == envelope.PreviousKeyEpoch)
                    ?? throw new InvalidDataException("A removed control-operation author has no authenticated cutoff.");
                if (envelope.OriginSequence > cutoff.HighestAcceptedControlSequence)
                    throw new InvalidDataException("A retained control operation exceeds its removal cutoff.");
            }
            controlItems.Add(new ValidatedControlOperation(operationSnapshot, envelope));
        }
        if (controlItems.Select(item => item.Envelope.OperationId).Distinct().Count() != controlItems.Count)
            throw new InvalidDataException("The enrollment bootstrap contains duplicate control-operation identifiers.");

        var additionItem = controlItems.SingleOrDefault(item => item.Envelope.OperationId == snapshot.AuthorizingAdditionOperationId)
            ?? throw new InvalidDataException("The exact authorizing device-addition operation is missing.");
        if (additionItem.Envelope.OperationType != UserControlOperationType.DeviceAddition || additionItem.Snapshot.Status != UserControlOperationStatus.Applied ||
            !Hashing.Verify(additionItem.Envelope.OperationHash, snapshot.AuthorizingAdditionOperationHash) ||
            targetAuthorization.AdditionOperationId != additionItem.Envelope.OperationId || targetAuthorization.AdditionOperationHash is null ||
            !Hashing.Verify(targetAuthorization.AdditionOperationHash, additionItem.Envelope.OperationHash))
            throw new InvalidDataException("The target authorization does not match an applied immutable addition operation.");
        var additionPayload = UserControlOperationEnvelopeUtil.DeserializeDeviceAdditionPayload(additionItem.Envelope.OperationPayload);
        if (additionPayload.NewDeviceId != _identity.LocalDeviceId || additionPayload.NewOriginInstanceId != _identity.OriginInstanceId ||
            !additionPayload.SignPublicKey.SequenceEqual(_identity.SignPublicKey) ||
            !additionPayload.AgreementPublicKey.SequenceEqual(_identity.AgreementPublicKey) ||
            !string.Equals(SyncIdentityUtil.NormalizeFingerprint(additionPayload.TlsCertFingerprint), SyncIdentityUtil.NormalizeFingerprint(_identity.FingerprintHex), StringComparison.OrdinalIgnoreCase) ||
            additionPayload.DeviceType != _identity.DeviceType || additionPayload.ResultingMembershipEpoch != userSnapshot.MembershipEpoch)
            throw new InvalidDataException("The authorizing addition payload does not authorize this exact target installation.");

        ValidateAppliedTransitionChains(controlItems, userSnapshot,
            snapshot.MembershipAuthorizations.Single(row => row.IsGenesis).MinimumKeyEpoch);

        var controlState = snapshot.ControlStates.SingleOrDefault(row => row.UserId == snapshot.PrimaryUserId)
            ?? throw new InvalidDataException("The authoritative control state is missing.");
        if (controlState.AppliedKeyEpoch != userSnapshot.KeyEpoch || controlState.AppliedMembershipEpoch != userSnapshot.MembershipEpoch)
            throw new InvalidDataException("The imported control state does not match canonical epochs.");

        var pendingItems = new List<ValidatedPendingSnapshot>();
        foreach (var pending in snapshot.PendingSnapshots)
        {
            if (!Enum.IsDefined(pending.Status))
                throw new InvalidDataException("A retained user snapshot has an invalid status.");
            if (pending.Status is UserSyncSnapshotStatus.IsolatedFork or UserSyncSnapshotStatus.RetiredForkEvidence)
            {
                if (string.IsNullOrWhiteSpace(pending.QuarantineReason) ||
                    pending.ConflictingSnapshotHash is { Length: not CryptographyConstants.Sha256HashSizeInBytes })
                {
                    throw new InvalidDataException("Quarantined snapshot evidence contains invalid diagnostics.");
                }
            }
            else
            {
                var hasQuarantineReason = !string.IsNullOrWhiteSpace(pending.QuarantineReason);
                var hasConflictingSnapshotHash = pending.ConflictingSnapshotHash is { Length: > 0 };
                if (hasQuarantineReason || hasConflictingSnapshotHash || pending.ConflictingEnvelopePayload is { Length: > 0 })
                    throw new InvalidDataException("Non-quarantined snapshot evidence contains quarantine metadata.");

                // Treat empty strings and zero-length byte arrays as the same absence value as null.
                // This keeps the imported persistence state canonical without accepting meaningful
                // quarantine diagnostics on a healthy snapshot status.
                pending.QuarantineReason = null;
                pending.ConflictingSnapshotHash = null;
            }

            var envelope = JsonSerializer.Deserialize(pending.EnvelopePayload, BackendJsonSerializerContext.Default.UserSnapshotEnvelope)
                ?? throw new InvalidDataException("A retained user snapshot envelope is invalid.");
            UserSnapshotEnvelopeUtil.ValidateStructureAndHash(envelope);
            if (envelope.UserId != snapshot.PrimaryUserId)
                throw new InvalidDataException("A retained user snapshot belongs to another user.");
            var authorization = FindAuthorization(snapshot.MembershipAuthorizations, envelope.OriginDeviceId, envelope.OriginInstanceId, envelope.MembershipEpoch, envelope.UserKeyEpoch);
            UserSnapshotEnvelopeUtil.VerifyWithSigningKey(envelope, authorization.SignPublicKey);
            var exclusions = controlItems.Where(item => item.Snapshot.Status == UserControlOperationStatus.Applied &&
                    item.Envelope.OperationType == UserControlOperationType.DeviceRemoval)
                .Select(item => UserControlOperationEnvelopeUtil.DeserializeDeviceRemovalPayload(item.Envelope.OperationPayload))
                .Where(removal => removal.ForkExclusion is not null).ToArray();
            var historicalExclusion = exclusions.SingleOrDefault(removal => removal.ForkExclusion!.AuthorizationId == authorization.AuthorizationId);
            if (pending.Status == UserSyncSnapshotStatus.RetiredForkEvidence)
            {
                if (authorization.IsActive || historicalExclusion is null)
                    throw new InvalidDataException("Historical fork evidence lacks its signed exclusion.");
                DeviceRemovalForkProofUtil.VerifyAuthorization(historicalExclusion, authorization);
            }
            else if (!authorization.IsActive)
            {
                if (!cutoffByNamespace.TryGetValue((envelope.UserId, envelope.OriginDeviceId, envelope.OriginInstanceId, envelope.UserKeyEpoch), out var cutoff) ||
                    envelope.OriginRevision > cutoff.HighestAcceptedSnapshotRevision)
                    throw new InvalidDataException("A retained user snapshot exceeds its removal cutoff.");
            }
            if (pending.ConflictingEnvelopePayload is { Length: > 0 } competing)
            {
                if (competing.Length > SyncConstants.MaxUserSnapshotEnvelopeBytes)
                    throw new InvalidDataException("The competing retained envelope is too large.");
                var competingEnvelope = JsonSerializer.Deserialize(competing, BackendJsonSerializerContext.Default.UserSnapshotEnvelope)
                    ?? throw new InvalidDataException("The competing retained envelope is missing.");
                UserSnapshotEnvelopeUtil.VerifyWithSigningKey(competingEnvelope, authorization.SignPublicKey);
                if (competingEnvelope.UserId != envelope.UserId || competingEnvelope.OriginDeviceId != envelope.OriginDeviceId ||
                    competingEnvelope.OriginInstanceId != envelope.OriginInstanceId || competingEnvelope.UserKeyEpoch != envelope.UserKeyEpoch ||
                    pending.ConflictingSnapshotHash is null || !Hashing.Verify(pending.ConflictingSnapshotHash, competingEnvelope.SnapshotHash))
                    throw new InvalidDataException("The competing retained envelope is outside its evidence namespace.");
            }
            if (pending.Status != UserSyncSnapshotStatus.RetiredForkEvidence && exclusions.Any(removal =>
                    envelope.Coverage.Any(entry => entry.OriginDeviceId == removal.RemovedDeviceId &&
                        entry.OriginInstanceId == removal.Origins[0].OriginInstanceId && entry.OriginRevision > 0)))
                throw new InvalidDataException("Enrollment contains canonical evidence from an excluded origin.");
            pendingItems.Add(new ValidatedPendingSnapshot(pending, envelope));
        }

        foreach (var knowledge in snapshot.RevisionKnowledge)
        {
            if (knowledge.HighestMergedRevision > 0 && controlItems.Where(item => item.Snapshot.Status == UserControlOperationStatus.Applied &&
                    item.Envelope.OperationType == UserControlOperationType.DeviceRemoval)
                .Select(item => UserControlOperationEnvelopeUtil.DeserializeDeviceRemovalPayload(item.Envelope.OperationPayload))
                .Any(removal => removal.ForkExclusion is not null && removal.RemovedDeviceId == knowledge.OriginDeviceId &&
                    removal.Origins.Any(origin => origin.OriginInstanceId == knowledge.OriginInstanceId)))
                throw new InvalidDataException("Enrollment canonical history includes a signed-excluded origin.");
            if (knowledge.UserId != snapshot.PrimaryUserId || knowledge.OriginDeviceId == Guid.Empty || knowledge.OriginInstanceId == Guid.Empty ||
                knowledge.UserKeyEpoch <= 0 || knowledge.HighestStoredRevision < 0 || knowledge.HighestMergedRevision < 0 ||
                (knowledge.HighestStoredRevision > 0 && knowledge.HighestStoredSnapshotHash.Length != CryptographyConstants.Sha256HashSizeInBytes))
                throw new InvalidDataException("The enrollment bootstrap contains invalid revision knowledge.");
        }

        var currentRemoteDevices = new List<DeviceEnrollmentDeviceSnapshot>();
        foreach (var activeGroup in snapshot.MembershipAuthorizations.Where(row => row.IsActive).GroupBy(row => row.DeviceId))
        {
            if (activeGroup.Key == _identity.LocalDeviceId)
                continue;
            var device = snapshot.Devices.SingleOrDefault(row => row.Id == activeGroup.Key)
                ?? throw new InvalidDataException("An active remote membership has no trusted device identity.");
            ValidateDeviceSnapshot(device);
            foreach (var auth in activeGroup)
            {
                if (!device.SignPublicKey.SequenceEqual(auth.SignPublicKey) ||
                    !Hashing.Verify(auth.AgreementPublicKeyHash, Hashing.SHA256Hash(device.PublicKey)) ||
                    !string.Equals(SyncIdentityUtil.NormalizeFingerprint(auth.TlsCertFingerprint), SyncIdentityUtil.NormalizeFingerprint(device.TlsCertFingerprint), StringComparison.OrdinalIgnoreCase) ||
                    auth.DeviceType != device.DeviceType)
                    throw new InvalidDataException("Current device identity conflicts with immutable membership history.");
            }
            currentRemoteDevices.Add(device);
        }

        return new ValidatedEnrollmentGraph(userSnapshot, controlState, controlItems, pendingItems, currentRemoteDevices);
    }

    private void VerifyUserSnapshot(DeviceEnrollmentUserSnapshot source)
    {
        SyncVersionStampComparer.Validate(source.GeneralUserDataVersion);
        if (source.UsernameHash.Length != CryptographyConstants.Sha256HashSizeInBytes ||
            source.UsernameSalt.Length != CryptographyConstants.Sha256HashSizeInBytes ||
            source.EncryptedPayload.Length == 0 || source.EncryptedGeneralUserDataPayload.Length == 0 ||
            source.EncryptedUserPasswordsDataPayload.Length == 0 || source.EncryptedUserDevicesDataPayload.Length == 0 ||
            source.IntegrityHash.Length != CryptographyConstants.Sha256HashSizeInBytes)
            throw new InvalidDataException("The enrollment bootstrap contains incomplete encrypted user data.");
        var user = new User();
        ApplyUser(source, user);
        if (!Hashing.Verify(source.IntegrityHash, user.IntegrityHash))
            throw new InvalidDataException("The enrollment bootstrap user integrity hash is invalid for its real epochs.");
    }

    private void ApplyUser(DeviceEnrollmentUserSnapshot source, User target)
    {
        target.UId = source.UId;
        target.UsernameHash = source.UsernameHash.ToArray();
        target.UsernameSalt = source.UsernameSalt.ToArray();
        target.SetGeneralUserDataVersion(source.GeneralUserDataVersion);
        target.PasswordSalt = source.PasswordSalt.ToArray();
        target.EncryptedPayload = source.EncryptedPayload.ToArray();
        target.EncryptedGeneralUserDataPayload = source.EncryptedGeneralUserDataPayload.ToArray();
        target.EncryptedUserPasswordsDataPayload = source.EncryptedUserPasswordsDataPayload.ToArray();
        target.EncryptedUserDevicesDataPayload = source.EncryptedUserDevicesDataPayload.ToArray();
        target.SavedKey = null;
        target.KeyEpoch = source.KeyEpoch;
        target.MembershipEpoch = source.MembershipEpoch;
        target.LastModifiedAt = UtcDateTimeUtil.ToUtc(source.LastModifiedAt);
        target.UserDataLastModifiedAt = UtcDateTimeUtil.ToUtc(source.UserDataLastModifiedAt);
        target.GeneralUserDataLastModifiedAt = UtcDateTimeUtil.ToUtc(source.GeneralUserDataLastModifiedAt);
        target.UserPasswordsDataLastModifiedAt = UtcDateTimeUtil.ToUtc(source.UserPasswordsDataLastModifiedAt);
        target.UserDevicesDataLastModifiedAt = UtcDateTimeUtil.ToUtc(source.UserDevicesDataLastModifiedAt);
        target.GenerateIntegrityHash();
    }

    private void ValidateUserDeviceRelationship(DeviceEnrollmentUserDeviceSnapshot row, Guid userId)
    {
        if (row.UserId != userId || row.DeviceId == Guid.Empty || row.LastModifiedAt == default || row.IsDeleted || row.DeletedAt is not null)
            throw new InvalidDataException("The enrollment bootstrap contains an invalid active user-device relationship.");

        var relationship = new UserDevice
        {
            UserId = row.UserId,
            DeviceId = row.DeviceId,
            IsSyncOn = row.IsSyncOn,
            IsDeleted = false,
            DeletedAt = null,
            LastModifiedAt = UtcDateTimeUtil.ToUtc(row.LastModifiedAt)
        };
        relationship.GenerateIntegrityHash();
        if (row.IntegrityHash.Length != CryptographyConstants.Sha256HashSizeInBytes ||
            !Hashing.Verify(row.IntegrityHash, relationship.IntegrityHash))
            throw new InvalidDataException("The enrollment bootstrap user-device relationship integrity hash is invalid.");
    }

    private void ValidateAuthorization(DeviceEnrollmentMembershipAuthorizationSnapshot row, Guid userId)
    {
        if (row.AuthorizationId == Guid.Empty || row.UserId != userId || row.DeviceId == Guid.Empty || row.OriginInstanceId == Guid.Empty ||
            row.SignPublicKey.Length == 0 || row.SignPublicKeyHash.Length != CryptographyConstants.Sha256HashSizeInBytes ||
            row.AgreementPublicKeyHash.Length != CryptographyConstants.Sha256HashSizeInBytes ||
            !Hashing.Verify(row.SignPublicKeyHash, Hashing.SHA256Hash(row.SignPublicKey)) ||
            string.IsNullOrWhiteSpace(row.TlsCertFingerprint) || !DeviceTypeDetector.IsValid(row.DeviceType) ||
            row.StartedMembershipEpoch <= 0 || row.MinimumKeyEpoch <= 0 ||
            (row.EndedMembershipEpoch.HasValue && row.EndedMembershipEpoch <= row.StartedMembershipEpoch) ||
            row.IsActive == row.EndedMembershipEpoch.HasValue ||
            (!row.IsGenesis && (!row.AdditionOperationId.HasValue || row.AuthorizationId != row.AdditionOperationId.Value ||
                                row.AdditionOperationHash is not { Length: CryptographyConstants.Sha256HashSizeInBytes })) ||
            (row.IsGenesis && (row.StartedMembershipEpoch != 1 || row.AdditionOperationId is not null ||
                               row.AdditionOperationHash is { Length: > 0 })) ||
            (!row.IsActive && (!row.RemovalOperationId.HasValue || row.RemovalOperationHash is not { Length: CryptographyConstants.Sha256HashSizeInBytes })))
            throw new InvalidDataException("The enrollment bootstrap contains invalid membership history.");
    }

    private void ValidateCutoff(DeviceEnrollmentRemovalCutoffSnapshot row, IReadOnlyDictionary<Guid, DeviceEnrollmentMembershipAuthorizationSnapshot> authById)
    {
        if (row.CutoffId == Guid.Empty || row.UserId == Guid.Empty || row.DeviceId == Guid.Empty || row.OriginInstanceId == Guid.Empty ||
            row.UserKeyEpoch <= 0 || row.HighestAcceptedSnapshotRevision < 0 || row.HighestAcceptedControlSequence < 0 ||
            row.ResultingMembershipEpoch <= 1 || row.RemovalOperationId == Guid.Empty ||
            row.RemovalOperationHash.Length != CryptographyConstants.Sha256HashSizeInBytes || !authById.TryGetValue(row.AuthorizationId, out var auth) ||
            auth.UserId != row.UserId || auth.DeviceId != row.DeviceId || auth.OriginInstanceId != row.OriginInstanceId || auth.IsActive ||
            auth.RemovalOperationId != row.RemovalOperationId || auth.RemovalOperationHash is null || !Hashing.Verify(auth.RemovalOperationHash, row.RemovalOperationHash))
            throw new InvalidDataException("The enrollment bootstrap contains an invalid removal cutoff.");
    }

    private UserMembershipAuthorization FindAuthorization(IEnumerable<DeviceEnrollmentMembershipAuthorizationSnapshot> rows, Guid deviceId, Guid originId, long membershipEpoch, long keyEpoch)
    {
        var row = rows.SingleOrDefault(item => item.DeviceId == deviceId && item.OriginInstanceId == originId &&
            item.StartedMembershipEpoch <= membershipEpoch && (!item.EndedMembershipEpoch.HasValue || membershipEpoch < item.EndedMembershipEpoch.Value) &&
            item.MinimumKeyEpoch <= keyEpoch && (!item.MaximumKeyEpoch.HasValue || keyEpoch <= item.MaximumKeyEpoch.Value))
            ?? throw new InvalidDataException("An immutable envelope author was never authorized for the signed epoch and key namespace.");
        return ToAuthorization(row);
    }

    private void ValidateControlPayload(
        UserControlOperationEnvelope envelope,
        IReadOnlyDictionary<Guid, DeviceEnrollmentMembershipAuthorizationSnapshot> authorizations)
    {
        switch (envelope.OperationType)
        {
            case UserControlOperationType.KeyEpochReplacement:
            {
                var payload = UserControlOperationEnvelopeUtil.DeserializeKeyEpochReplacementPayload(envelope.OperationPayload);
                if (payload.UserId != envelope.UserId || payload.PreviousKeyEpoch != envelope.PreviousKeyEpoch || payload.ResultingKeyEpoch != envelope.ResultingKeyEpoch ||
                    payload.MembershipEpoch != envelope.PreviousMembershipEpoch)
                    throw new InvalidDataException("A key-epoch payload does not match its immutable header.");
                break;
            }
            case UserControlOperationType.DeviceAddition:
            {
                var payload = UserControlOperationEnvelopeUtil.DeserializeDeviceAdditionPayload(envelope.OperationPayload);
                if (payload.UserId != envelope.UserId || payload.KeyEpoch != envelope.PreviousKeyEpoch || payload.PreviousMembershipEpoch != envelope.PreviousMembershipEpoch ||
                    payload.ResultingMembershipEpoch != envelope.ResultingMembershipEpoch)
                    throw new InvalidDataException("A device-addition payload does not match its immutable header.");
                break;
            }
            case UserControlOperationType.DeviceRemoval:
            {
                var payload = UserControlOperationEnvelopeUtil.DeserializeDeviceRemovalPayload(envelope.OperationPayload);
                if (payload.UserId != envelope.UserId || payload.KeyEpoch != envelope.PreviousKeyEpoch || payload.PreviousMembershipEpoch != envelope.PreviousMembershipEpoch ||
                    payload.ResultingMembershipEpoch != envelope.ResultingMembershipEpoch)
                    throw new InvalidDataException("A device-removal payload does not match its immutable header.");
                foreach (var authorizationId in payload.Origins.Select(origin => origin.AuthorizationId).Distinct())
                {
                    if (!authorizations.TryGetValue(authorizationId, out var target))
                        throw new InvalidDataException("The removal references a missing installation authorization.");
                    DeviceRemovalEvidenceUtil.ValidateAuthorization(payload, ToAuthorization(target));
                    if (payload.ForkExclusion is not null)
                        DeviceRemovalForkProofUtil.VerifyAuthorization(payload, ToAuthorization(target));
                }
                foreach (var origin in payload.Origins)
                {
                    if (!authorizations.TryGetValue(origin.AuthorizationId, out var authorization) ||
                        authorization.UserId != payload.UserId || authorization.DeviceId != payload.RemovedDeviceId ||
                        authorization.OriginInstanceId != origin.OriginInstanceId ||
                        !Hashing.Verify(authorization.SignPublicKeyHash, origin.SignPublicKeyHash) ||
                        (authorization.IsGenesis
                            ? authorization.StartedMembershipEpoch != 1 || origin.AdditionOperationId is not null ||
                              origin.AdditionOperationHash is not null
                            : authorization.AdditionOperationId is null || authorization.AdditionOperationHash is null ||
                              origin.AdditionOperationId != authorization.AdditionOperationId || origin.AdditionOperationHash is null ||
                              !Hashing.Verify(origin.AdditionOperationHash, authorization.AdditionOperationHash)))
                        throw new InvalidDataException("A signed removal cutoff conflicts with immutable membership history.");
                }
                break;
            }
            default:
                throw new InvalidDataException("Unsupported control operation in enrollment bootstrap.");
        }
    }

    private void ValidateAppliedTransitionChains(IReadOnlyList<ValidatedControlOperation> operations, DeviceEnrollmentUserSnapshot user, long snapshotGenesisKeyEpoch)
    {
        var membership = operations.Where(item => item.Snapshot.Status == UserControlOperationStatus.Applied &&
            item.Envelope.OperationType is UserControlOperationType.DeviceAddition or UserControlOperationType.DeviceRemoval).ToList();
        if (membership.Count != user.MembershipEpoch - 1 ||
            membership.Select(item => item.Envelope.PreviousMembershipEpoch).Distinct().Count() != membership.Count ||
            membership.Any(item => item.Envelope.PreviousMembershipEpoch < 1 ||
                item.Envelope.ResultingMembershipEpoch > user.MembershipEpoch))
            throw new InvalidDataException("The applied membership transition history is incomplete or ambiguous.");

        var key = operations.Where(item => item.Snapshot.Status == UserControlOperationStatus.Applied && item.Envelope.OperationType == UserControlOperationType.KeyEpochReplacement).ToList();
        // A verified local-only recovery starts a new genesis in a fresh key namespace.
        // Every transition from that genesis must still be present and unambiguous.
        if (key.Count != user.KeyEpoch - snapshotGenesisKeyEpoch ||
            key.Select(item => item.Envelope.PreviousKeyEpoch).Distinct().Count() != key.Count ||
            key.Any(item => item.Envelope.PreviousKeyEpoch < snapshotGenesisKeyEpoch ||
                item.Envelope.ResultingKeyEpoch > user.KeyEpoch))
            throw new InvalidDataException("The applied key transition history is incomplete or ambiguous.");
    }

    private void ValidateDeviceSnapshot(DeviceEnrollmentDeviceSnapshot source)
    {
        if (source.Id == Guid.Empty || source.PublicKey.Length == 0 || source.SignPublicKey.Length == 0 ||
            string.IsNullOrWhiteSpace(source.TlsCertFingerprint) || !DeviceTypeDetector.IsValid(source.DeviceType))
            throw new InvalidDataException("The enrollment bootstrap contains an incomplete current device identity.");
        var device = new Device
        {
            Id = source.Id, PublicKey = source.PublicKey.ToArray(), SignPublicKey = source.SignPublicKey.ToArray(),
            TlsCertFingerprint = SyncIdentityUtil.NormalizeFingerprint(source.TlsCertFingerprint), DeviceType = source.DeviceType,
            LastKnownHash = source.LastKnownHash.ToArray(), LastSync = UtcDateTimeUtil.ToUtc(source.LastSync), LastSeen = UtcDateTimeUtil.ToUtc(source.LastSeen),
            IsTrusted = source.IsTrusted, IsBlocked = source.IsBlocked, BlockedReason = source.BlockedReason, BlockedAt = UtcDateTimeUtil.ToUtc(source.BlockedAt),
            InvalidSyncAttemptCount = source.InvalidSyncAttemptCount, LastInvalidSyncAttemptAt = UtcDateTimeUtil.ToUtc(source.LastInvalidSyncAttemptAt),
            LastModifiedAt = UtcDateTimeUtil.ToUtc(source.LastModifiedAt)
        };
        device.GenerateIntegrityHash();
        if (source.IntegrityHash.Length != CryptographyConstants.Sha256HashSizeInBytes || !Hashing.Verify(source.IntegrityHash, device.IntegrityHash))
            throw new InvalidDataException("The enrollment bootstrap current device integrity hash is invalid.");
    }

    private async Task UpsertRemoteDeviceAsync(IDeviceRepository devices, IUserDeviceRepository userDevices, DeviceEnrollmentDeviceSnapshot source, CancellationToken ct)
    {
        var existing = await devices.GetByIdAsync(source.Id, ct);
        var isNew = existing is null;
        if (existing is null)
            existing = new Device { Id = source.Id };
        else
        {
            var identityDiffers = (!existing.SignPublicKey.SequenceEqual(source.SignPublicKey) && existing.SignPublicKey.Length != 0) ||
                (!existing.PublicKey.SequenceEqual(source.PublicKey) && existing.PublicKey.Length != 0) ||
                (!string.Equals(SyncIdentityUtil.NormalizeFingerprint(existing.TlsCertFingerprint), SyncIdentityUtil.NormalizeFingerprint(source.TlsCertFingerprint), StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(existing.TlsCertFingerprint)) ||
                existing.DeviceType != source.DeviceType;
            if (identityDiffers && await userDevices.HasAnyActiveLinkForDeviceAsync(source.Id, ct))
                throw new InvalidDataException("A current remote device conflicts with an identity still used by an active membership link.");
        }
        existing.PublicKey = source.PublicKey.ToArray();
        existing.SignPublicKey = source.SignPublicKey.ToArray();
        existing.TlsCertFingerprint = SyncIdentityUtil.NormalizeFingerprint(source.TlsCertFingerprint);
        existing.DeviceType = source.DeviceType;
        existing.LastKnownHash = source.LastKnownHash.ToArray();
        existing.LastSync = UtcDateTimeUtil.ToUtc(source.LastSync);
        existing.LastSeen = UtcDateTimeUtil.ToUtc(source.LastSeen);
        existing.IsTrusted = true;
        existing.IsBlocked = source.IsBlocked;
        existing.BlockedReason = source.BlockedReason;
        existing.BlockedAt = UtcDateTimeUtil.ToUtc(source.BlockedAt);
        existing.InvalidSyncAttemptCount = source.InvalidSyncAttemptCount;
        existing.LastInvalidSyncAttemptAt = UtcDateTimeUtil.ToUtc(source.LastInvalidSyncAttemptAt);
        existing.LastModifiedAt = UtcDateTimeUtil.ToUtc(source.LastModifiedAt);
        existing.GenerateIntegrityHash();
        if (isNew)
            await devices.AddAsync(existing, ct);
        else
            devices.Update(existing);
    }

    private UserSyncSnapshot CreateSnapshotRow(ValidatedPendingSnapshot item, UserSnapshotEnvelope envelope) => new()
    {
        UserId = envelope.UserId,
        OriginDeviceId = envelope.OriginDeviceId,
        OriginInstanceId = envelope.OriginInstanceId,
        OriginRevision = envelope.OriginRevision,
        UserKeyEpoch = envelope.UserKeyEpoch,
        MembershipEpoch = envelope.MembershipEpoch,
        CreatedAtUtc = envelope.CreatedAtUtc,
        ReceivedAtUtc = UtcDateTimeUtil.ToUtc(item.Snapshot.ReceivedAtUtc),
        SnapshotHash = envelope.SnapshotHash.ToArray(),
        OriginSignPublicKey = envelope.OriginSignPublicKey.ToArray(),
        OriginSignature = envelope.OriginSignature.ToArray(),
        EnvelopePayload = item.Snapshot.EnvelopePayload.ToArray(),
        Status = item.Snapshot.Status == UserSyncSnapshotStatus.LocalPublished
            ? UserSyncSnapshotStatus.MergedReceipt
            : item.Snapshot.Status,
        QuarantineReason = item.Snapshot.QuarantineReason,
        ConflictingSnapshotHash = item.Snapshot.ConflictingSnapshotHash?.ToArray(),
        ConflictingEnvelopePayload = item.Snapshot.ConflictingEnvelopePayload?.ToArray()
    };

    private void CopySnapshotRow(UserSyncSnapshot source, UserSyncSnapshot target)
    {
        target.OriginRevision = source.OriginRevision;
        target.MembershipEpoch = source.MembershipEpoch;
        target.CreatedAtUtc = source.CreatedAtUtc;
        target.ReceivedAtUtc = source.ReceivedAtUtc;
        target.SnapshotHash = source.SnapshotHash;
        target.OriginSignPublicKey = source.OriginSignPublicKey;
        target.OriginSignature = source.OriginSignature;
        target.EnvelopePayload = source.EnvelopePayload;
        target.Status = source.Status;
        target.QuarantineReason = source.QuarantineReason;
        target.ConflictingSnapshotHash = source.ConflictingSnapshotHash;
        target.ConflictingEnvelopePayload = source.ConflictingEnvelopePayload;
    }

    private bool HashesEqual(byte[]? left, byte[]? right)
    {
        if (left is null || right is null)
            return left is null && right is null;
        return Hashing.Verify(left, right);
    }

    private UserMembershipAuthorization ToAuthorization(DeviceEnrollmentMembershipAuthorizationSnapshot row) => new()
    {
        AuthorizationId = row.AuthorizationId, UserId = row.UserId, DeviceId = row.DeviceId, OriginInstanceId = row.OriginInstanceId,
        SignPublicKey = row.SignPublicKey.ToArray(), SignPublicKeyHash = row.SignPublicKeyHash.ToArray(), AgreementPublicKeyHash = row.AgreementPublicKeyHash.ToArray(),
        TlsCertFingerprint = SyncIdentityUtil.NormalizeFingerprint(row.TlsCertFingerprint), DeviceType = row.DeviceType,
        StartedMembershipEpoch = row.StartedMembershipEpoch, EndedMembershipEpoch = row.EndedMembershipEpoch,
        MinimumKeyEpoch = row.MinimumKeyEpoch, MaximumKeyEpoch = row.MaximumKeyEpoch, IsActive = row.IsActive, IsGenesis = row.IsGenesis,
        AdditionOperationId = row.AdditionOperationId,
        AdditionOperationHash = row.IsGenesis && row.AdditionOperationId is null && row.AdditionOperationHash is { Length: 0 }
            ? null : row.AdditionOperationHash?.ToArray(),
        RemovalOperationId = row.RemovalOperationId,
        RemovalOperationHash = row.RemovalOperationHash is { Length: > 0 }
            ? row.RemovalOperationHash.ToArray() : null,
        CreatedAtUtc = UtcDateTimeUtil.ToUtc(row.CreatedAtUtc), EndedAtUtc = UtcDateTimeUtil.ToUtc(row.EndedAtUtc)
    };

    private UserOriginRemovalCutoff ToCutoff(DeviceEnrollmentRemovalCutoffSnapshot row) => new()
    {
        CutoffId = row.CutoffId, UserId = row.UserId, DeviceId = row.DeviceId, OriginInstanceId = row.OriginInstanceId,
        UserKeyEpoch = row.UserKeyEpoch, HighestAcceptedSnapshotRevision = row.HighestAcceptedSnapshotRevision,
        HighestAcceptedControlSequence = row.HighestAcceptedControlSequence, ResultingMembershipEpoch = row.ResultingMembershipEpoch,
        AuthorizationId = row.AuthorizationId, RemovalOperationId = row.RemovalOperationId,
        RemovalOperationHash = row.RemovalOperationHash.ToArray(), CreatedAtUtc = UtcDateTimeUtil.ToUtc(row.CreatedAtUtc)
    };

    private void RequireSameAuthorization(UserMembershipAuthorization existing, DeviceEnrollmentMembershipAuthorizationSnapshot row)
    {
        var imported = ToAuthorization(row);
        if (existing.UserId != imported.UserId || existing.DeviceId != imported.DeviceId || existing.OriginInstanceId != imported.OriginInstanceId ||
            !existing.SignPublicKey.SequenceEqual(imported.SignPublicKey) || existing.StartedMembershipEpoch != imported.StartedMembershipEpoch ||
            existing.EndedMembershipEpoch != imported.EndedMembershipEpoch || existing.IsActive != imported.IsActive ||
            existing.AdditionOperationId != imported.AdditionOperationId || existing.RemovalOperationId != imported.RemovalOperationId)
            throw new InvalidDataException("A locally retained membership authorization conflicts with the enrollment bootstrap.");
    }

    private void RequireSameCutoff(UserOriginRemovalCutoff existing, DeviceEnrollmentRemovalCutoffSnapshot row)
    {
        if (existing.CutoffId != row.CutoffId || existing.AuthorizationId != row.AuthorizationId || existing.RemovalOperationId != row.RemovalOperationId ||
            existing.HighestAcceptedSnapshotRevision != row.HighestAcceptedSnapshotRevision || existing.HighestAcceptedControlSequence != row.HighestAcceptedControlSequence ||
            !Hashing.Verify(existing.RemovalOperationHash, row.RemovalOperationHash))
            throw new InvalidDataException("A locally retained removal cutoff conflicts with the enrollment bootstrap.");
    }

}
