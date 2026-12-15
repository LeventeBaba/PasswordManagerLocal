using System.Text.Json;
using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Constants;
using PasswordManagerLocal.Common.Backend.Diagnostics;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Models.Encrypted;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Sync.Tombstones;
using System.Security.Cryptography;
using PasswordManagerLocal.Common.Backend.Internal.Recovery;
using PasswordManagerLocal.Common.Backend.Utils;
using PasswordManagerLocal.Common.Backend.Sync.Enrollment;
using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Devices;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Recovery;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Vault;
using PasswordManagerLocal.Common.Backend.Internal.Serialization;
using PasswordManagerLocal.Common.Backend.Sync.ControlOperations;
using PasswordManagerLocal.Common.Backend.Sync.Snapshots;
using PasswordManagerLocal.Common.Contracts.Exceptions;
using PasswordManagerLocal.Common.Contracts.Responses;

namespace PasswordManagerLocal.Common.Backend.Services.Recovery;

/// <summary>Checks and repairs retained membership history without changing profile contents.</summary>
public sealed class SelfDiagnosticsService : ISelfDiagnosticsService
{
    private readonly IUserLookupService _users;
    private readonly IUserLifecycleCoordinator _lifecycle;
    private readonly IDeviceIdentityService _identity;
    private readonly ILocalUserDeviceRepository _localLinks;
    private readonly IUserMembershipAuthorizationRepository _authorizations;
    private readonly IUserDeviceRepository _userDevices;
    private readonly IUserControlOperationRepository _operations;
    private readonly IUserOriginRemovalCutoffRepository _cutoffs;
    private readonly IUserControlStateRepository _states;
    private readonly IUserDataReaderService _userDataReader;
    private readonly IUserDataWriterService _userDataWriter;
    private readonly ISyncVersionClockService _versionClock;
    private readonly ISyncRuntimeService _syncRuntime;
    private bool _historyResetCommitted;

    private readonly IRevocationDeliveryService? _revocationDelivery;

    public SelfDiagnosticsService(
        IUserLookupService users,
        IUserLifecycleCoordinator lifecycle,
        IDeviceIdentityService identity,
        ILocalUserDeviceRepository localLinks,
        IUserMembershipAuthorizationRepository authorizations,
        IUserDeviceRepository userDevices,
        IUserControlOperationRepository operations,
        IUserOriginRemovalCutoffRepository cutoffs,
        IUserControlStateRepository states,
        IUserDataReaderService userDataReader,
        IUserDataWriterService userDataWriter,
        ISyncVersionClockService versionClock,
        IUserRepository userRepository,
        IUnitOfWork uow,
        IUserRevisionKnowledgeRepository knowledge,
        IUserSyncSnapshotRepository snapshots,
        IUserSyncStateRepository syncStates,
        IDeviceEnrollmentCommitRepository enrollmentCommits,
        IUserSyncKeyResolverService keyResolver,
        IUserCanonicalHealthService canonicalHealth,
        IUserLoginIdentityProjectionService loginIdentities,
        IDeletedUserBarrierRepository deletionBarriers,
        IUserSyncFaultRepository faults,
        IUserRecoveryJournalService recoveryJournal,
        IUserCanonicalCheckpointRepository checkpoints,
        IUserSnapshotMergeCoordinator snapshotMerge,
        IUserMembershipAuthorizationService membershipVerifier,
        ICredentialVerificationService credentialVerification,
        ISyncRuntimeService syncRuntime,
        IRevocationDeliveryService? revocationDelivery = null)
    {
        _revocationDelivery = revocationDelivery;
        _users = users;
        _lifecycle = lifecycle;
        _identity = identity;
        _localLinks = localLinks;
        _authorizations = authorizations;
        _userDevices = userDevices;
        _operations = operations;
        _cutoffs = cutoffs;
        _states = states;
        _userDataReader = userDataReader;
        _userDataWriter = userDataWriter;
        _versionClock = versionClock;
        _userRepository = userRepository;
        _uow = uow;
        _knowledge = knowledge;
        _snapshots = snapshots;
        _syncStates = syncStates;
        _enrollmentCommits = enrollmentCommits;
        _keyResolver = keyResolver;
        _canonicalHealth = canonicalHealth;
        _loginIdentities = loginIdentities;
        _deletionBarriers = deletionBarriers;
        _faults = faults;
        _recoveryJournal = recoveryJournal;
        _checkpoints = checkpoints;
        _snapshotMerge = snapshotMerge;
        _membershipVerifier = membershipVerifier;
        _credentialVerification = credentialVerification;
        _syncRuntime = syncRuntime;
    }




    public async Task<SelfDiagnosticsResultResponse> RunAsync(Guid token, CancellationToken ct = default)
    {
        var userId = (await _users.GetAndVerifyUserAsync(token, ct)).UId;
        return await ExecuteWithRuntimeRefreshAsync(userId,
            lifecycleToken => RunUnderLifecycleAsync(token, allowRepair: true, lifecycleToken), ct);
    }


    private async Task<SelfDiagnosticsResultResponse> RunUnderLifecycleAsync(
        Guid token, bool allowRepair, CancellationToken lifecycleToken)
    {
        var user = await _users.GetAndVerifyUserAsync(token, lifecycleToken);
        var findings = new HashSet<string>();
        if (await _deletionBarriers.ExistsAsync(user.UId, lifecycleToken))
            findings.Add("RecoveryBlockedAccountDeletion");
        foreach (var fault in (await _faults.ListActiveForUserAsync(user.UId, lifecycleToken))
                     .Where(fault => fault.Status != UserSyncHealthStatus.Healthy))
        {
            if (UserSyncFaultPolicy.IsTerminal(fault)) findings.Add("RecoveryBlockedTerminalConflict");
            if (fault.Scope == UserSyncFaultScope.Database) findings.Add("RecoveryBlockedDatabase");
            else if (fault.Scope == UserSyncFaultScope.ControlPlane) findings.Add("ControlStateInvalid");
            else if (fault.BlocksPublishing || fault.BlocksMerge || fault.BlocksLogin || fault.BlocksGarbageCollection || fault.BlocksLifecycle)
                findings.Add("RecoveryRiskSyncFault");
        }
        if (_keyResolver.TryResolve(user, out var verificationKey, out var verificationConfidence) && verificationKey is not null)
        {
            using (verificationKey)
            {
                var health = await _canonicalHealth.VerifyAsync(user, verificationKey, verificationConfidence, recordFault: false, ct: lifecycleToken);
                if (!health.FullyVerified)
                    findings.Add(health.CheckpointVerified ? "RecoveryBlockedDataVerification" : "CanonicalCheckpointInvalid");
            }
        }
        else findings.Add("RecoveryBlockedKeyUnavailable");
        var local = await _localLinks.GetAsync(user.UId, lifecycleToken);
        var rows = await _authorizations.ListForUserAsync(user.UId, lifecycleToken);
        var own = rows.Where(row => row.IsActive && row.DeviceId == _identity.LocalDeviceId &&
                                     row.OriginInstanceId == _identity.OriginInstanceId).ToArray();
        var localIdentityMatches = local is not null && local.IsIntegrityValid() &&
            local.LocalDeviceIdentityId == _identity.LocalDeviceId && own.Length == 1 &&
            own[0].SignPublicKey.SequenceEqual(_identity.SignPublicKey) &&
            Hashing.Verify(own[0].SignPublicKeyHash, Hashing.SHA256Hash(_identity.SignPublicKey)) &&
            Hashing.Verify(own[0].AgreementPublicKeyHash, Hashing.SHA256Hash(_identity.AgreementPublicKey)) &&
            FingerprintsMatch(own[0].TlsCertFingerprint, _identity.FingerprintHex) &&
            own[0].DeviceType == _identity.DeviceType && own[0].MinimumKeyEpoch > 0 &&
            own[0].MinimumKeyEpoch <= user.KeyEpoch &&
            (own[0].MaximumKeyEpoch is not long localMaximum || localMaximum >= user.KeyEpoch);
        if (!localIdentityMatches)
            findings.Add("LocalMembershipInvalid");
        try
        {
            await _membershipVerifier.VerifyLocalInstallationAsync(user.UId, user.KeyEpoch, user.MembershipEpoch, lifecycleToken);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            findings.Add("RecoveryBlockedLocalAuthorization");
        }

        if (rows.Count(row => row.IsGenesis && row.StartedMembershipEpoch == 1) != 1)
            findings.Add("GenesisHistoryInvalid");

        if (rows.Where(row => row.IsActive).GroupBy(row => row.DeviceId).Any(group => group.Count() != 1) ||
            rows.GroupBy(row => (row.DeviceId, row.OriginInstanceId)).Any(group => group.Count() != 1) ||
            rows.Any(row => row.AuthorizationId == Guid.Empty) ||
            rows.Select(row => row.AuthorizationId).Distinct().Count() != rows.Count)
        {
            findings.Add("MembershipHistoryInvalid");
        }

        var remoteLinks = (await _userDevices.ListByUserWithDevicesAsync(user.UId, lifecycleToken))
            .Where(link => link.DeviceId != _identity.LocalDeviceId).ToArray();
        // Check both directions. A retained link must not remain active after its
        // membership ended, or when its authorization row is missing altogether.
        if (remoteLinks.Any(link => !link.IsDeleted &&
            (!link.IsIntegrityValid() || !rows.Any(row => row.IsActive && row.DeviceId == link.DeviceId))))
            findings.Add("DeviceLinkInvalid");
        foreach (var authorization in rows.Where(row => row.IsActive && row.DeviceId != _identity.LocalDeviceId))
        {
            var links = remoteLinks.Where(link => link.DeviceId == authorization.DeviceId).ToArray();
            if (links.Length != 1 || links[0].IsDeleted || !links[0].IsIntegrityValid())
            {
                findings.Add("DeviceLinkInvalid");
                continue;
            }

            var device = links[0].Device;
            if (device is null || !device.IsIntegrityValid() ||
                !device.SignPublicKey.SequenceEqual(authorization.SignPublicKey) ||
                !Hashing.Verify(authorization.AgreementPublicKeyHash, Hashing.SHA256Hash(device.PublicKey)) ||
                !FingerprintsMatch(device.TlsCertFingerprint, authorization.TlsCertFingerprint) ||
                device.DeviceType != authorization.DeviceType)
            {
                findings.Add("DeviceRecordInvalid");
            }
        }

        var state = await _states.GetAsync(user.UId, lifecycleToken);
        if (state is null || state.HasConflict || state.AppliedMembershipEpoch != user.MembershipEpoch ||
            state.AppliedKeyEpoch != user.KeyEpoch)
        {
            findings.Add("ControlStateInvalid");
        }

        var operations = await _operations.ListForUserAsync(user.UId, lifecycleToken);
        var localOperations = operations.Where(operation =>
            operation.Status != UserControlOperationStatus.Rejected &&
            operation.OriginDeviceId == _identity.LocalDeviceId &&
            operation.OriginInstanceId == _identity.OriginInstanceId).ToArray();
        if (state is not null && (state.NextOriginSequence <= 0 || state.NextOriginSequence >= long.MaxValue - 1 ||
            (localOperations.Length > 0 &&
             (state.LocalOriginInstanceId != _identity.OriginInstanceId ||
              state.NextOriginSequence <= localOperations.Max(operation => operation.OriginSequence)))))
        {
            findings.Add("ControlSequenceInvalid");
        }

        if (findings.Contains("MembershipHistoryInvalid"))
            return await CompleteHistoryRepairAsync(token, user, findings, allowRepair, lifecycleToken);

        var membershipTransitions = operations.Where(operation => operation.Status == UserControlOperationStatus.Applied &&
            operation.OperationType is UserControlOperationType.DeviceAddition or UserControlOperationType.DeviceRemoval).ToArray();
        if (membershipTransitions.LongLength != user.MembershipEpoch - 1 ||
            membershipTransitions.Select(operation => operation.PreviousMembershipEpoch).Distinct().Count() != membershipTransitions.Length ||
            membershipTransitions.Any(operation => operation.PreviousMembershipEpoch < 1 ||
                operation.ResultingMembershipEpoch != operation.PreviousMembershipEpoch + 1 ||
                operation.ResultingMembershipEpoch > user.MembershipEpoch))
            findings.Add("SignedRemovalHistoryInvalid");

        var byId = rows.ToDictionary(row => row.AuthorizationId);
        foreach (var row in rows)
        {
            if (!Hashing.Verify(row.SignPublicKeyHash, Hashing.SHA256Hash(row.SignPublicKey)))
                findings.Add("MembershipIdentityInvalid");

            if (row.IsGenesis)
            {
                if (row.StartedMembershipEpoch != 1 || row.AdditionOperationId is not null ||
                    row.AdditionOperationHash is not null)
                {
                    findings.Add("GenesisHistoryInvalid");
                }
                continue;
            }

            if (row.AdditionOperationId is not Guid additionOperationId || additionOperationId != row.AuthorizationId ||
                row.AdditionOperationHash is not { Length: SyncConstants.SyncDeltaPayloadHashBytes })
            {
                findings.Add("AdditionHistoryInvalid");
                continue;
            }

            var retained = operations.Where(item => item.OperationId == additionOperationId).Take(2).ToArray();
            try
            {
                if (retained.Length != 1 || retained[0].Status != UserControlOperationStatus.Applied ||
                    retained[0].OperationType != UserControlOperationType.DeviceAddition)
                {
                    throw new InvalidDataException("The signed device addition is missing.");
                }

                var envelope = UserControlOperationEnvelopeUtil.Deserialize(retained[0].EnvelopePayload);
                var authors = rows.Where(item =>
                    item.DeviceId == envelope.OriginDeviceId &&
                    item.OriginInstanceId == envelope.OriginInstanceId &&
                    item.StartedMembershipEpoch <= envelope.PreviousMembershipEpoch &&
                    (item.EndedMembershipEpoch is null || item.EndedMembershipEpoch > envelope.PreviousMembershipEpoch))
                    .Take(2).ToArray();
                if (!OperationMatches(retained[0], envelope) || authors.Length != 1 ||
                    !Hashing.Verify(authors[0].SignPublicKeyHash, Hashing.SHA256Hash(authors[0].SignPublicKey)) ||
                    envelope.PreviousKeyEpoch < authors[0].MinimumKeyEpoch ||
                    (authors[0].MaximumKeyEpoch is long maximum && envelope.PreviousKeyEpoch > maximum) ||
                    !AdditionMatches(row, envelope) ||
                    !Hashing.Verify(row.AdditionOperationHash, envelope.OperationHash))
                {
                    throw new InvalidDataException("The signed device addition does not match its authorization.");
                }

                UserControlOperationEnvelopeUtil.VerifyWithSigningKey(envelope, authors[0].SignPublicKey);
            }
            catch (Exception ex) when (ex is InvalidDataException or UnauthorizedAccessException or ArgumentException or JsonException or OverflowException)
            {
                findings.Add("AdditionHistoryInvalid");
                BackendDebugLog.Warning(
                    $"Self diagnostics found invalid addition history. UserId={user.UId}, AuthorizationId={row.AuthorizationId}.",
                    ex,
                    "SelfDiagnostics");
            }
        }

        foreach (var operation in operations.Where(operation => operation.Status == UserControlOperationStatus.Applied &&
                     operation.OperationType != UserControlOperationType.AccountDeletion))
        {
            try
            {
                var envelope = UserControlOperationEnvelopeUtil.Deserialize(operation.EnvelopePayload);
                var author = await _authorizations.GetForSignedEpochAsync(user.UId, envelope.OriginDeviceId,
                    envelope.OriginInstanceId, envelope.PreviousMembershipEpoch, lifecycleToken);
                if (!OperationMatches(operation, envelope) || author is null ||
                    envelope.PreviousKeyEpoch < author.MinimumKeyEpoch ||
                    (author.MaximumKeyEpoch is long maximum && envelope.PreviousKeyEpoch > maximum))
                    throw new InvalidDataException("An applied control operation has inconsistent history.");
                UserControlOperationEnvelopeUtil.VerifyWithSigningKey(envelope, author.SignPublicKey);
                if (envelope.OperationType == UserControlOperationType.KeyEpochReplacement)
                {
                    var payload = UserControlOperationEnvelopeUtil.DeserializeKeyEpochReplacementPayload(envelope.OperationPayload);
                    if (payload.UserId != user.UId || payload.PreviousKeyEpoch != envelope.PreviousKeyEpoch ||
                        payload.ResultingKeyEpoch != envelope.ResultingKeyEpoch || payload.MembershipEpoch != envelope.PreviousMembershipEpoch)
                        throw new InvalidDataException("The key transition disagrees with its signed header.");
                }
            }
            catch (Exception ex) when (ex is InvalidDataException or UnauthorizedAccessException or ArgumentException or JsonException or OverflowException)
            {
                findings.Add("ControlHistoryInvalid");
                BackendDebugLog.Warning($"Invalid applied control history. UserId={user.UId}, OperationId={operation.OperationId}.", ex, "SelfDiagnostics");
            }
        }
        var genesisRows = rows.Where(row => row.IsGenesis).ToArray();
        if (genesisRows.Length == 1)
        {
            var keyTransitions = operations.Where(operation => operation.Status == UserControlOperationStatus.Applied &&
                operation.OperationType == UserControlOperationType.KeyEpochReplacement).ToArray();
            if (keyTransitions.LongLength != user.KeyEpoch - genesisRows[0].MinimumKeyEpoch ||
                keyTransitions.Select(operation => operation.PreviousKeyEpoch).Distinct().Count() != keyTransitions.Length ||
                keyTransitions.Any(operation => operation.PreviousKeyEpoch < genesisRows[0].MinimumKeyEpoch ||
                    operation.ResultingKeyEpoch != operation.PreviousKeyEpoch + 1 || operation.ResultingKeyEpoch > user.KeyEpoch))
                findings.Add("ControlHistoryInvalid");
        }

        var existingCutoffs = await _cutoffs.ListForUserAsync(user.UId, lifecycleToken);
        var cutoffByNamespace = existingCutoffs
            .GroupBy(row => (row.DeviceId, row.OriginInstanceId, row.UserKeyEpoch))
            .ToDictionary(group => group.Key, group => group.ToArray());
        if (cutoffByNamespace.Any(entry => entry.Value.Length != 1))
            findings.Add("RemovalCutoffInvalid");

        var expectedCutoffs = new Dictionary<(Guid DeviceId, Guid OriginId, long KeyEpoch), UserOriginRemovalCutoff>();
        foreach (var operation in operations.Where(item =>
                     item.Status == UserControlOperationStatus.Applied &&
                     item.OperationType == UserControlOperationType.DeviceRemoval))
        {
            try
            {
                var envelope = UserControlOperationEnvelopeUtil.Deserialize(operation.EnvelopePayload);
                var author = await _authorizations.GetForSignedEpochAsync(
                    user.UId,
                    envelope.OriginDeviceId,
                    envelope.OriginInstanceId,
                    envelope.PreviousMembershipEpoch,
                    lifecycleToken);
                if (!OperationMatches(operation, envelope) || author is null ||
                    envelope.PreviousKeyEpoch < author.MinimumKeyEpoch ||
                    (author.MaximumKeyEpoch is long maximum && envelope.PreviousKeyEpoch > maximum))
                {
                    throw new InvalidDataException("The retained removal operation or signer is inconsistent.");
                }

                UserControlOperationEnvelopeUtil.VerifyWithSigningKey(envelope, author.SignPublicKey);
                var payload = UserControlOperationEnvelopeUtil.DeserializeDeviceRemovalPayload(envelope.OperationPayload);
                if (payload.UserId != user.UId || payload.PreviousMembershipEpoch != envelope.PreviousMembershipEpoch ||
                    payload.ResultingMembershipEpoch != envelope.ResultingMembershipEpoch ||
                    payload.KeyEpoch != envelope.PreviousKeyEpoch)
                {
                    throw new InvalidDataException("The retained removal payload header is inconsistent.");
                }

                foreach (var authorizationId in payload.Origins.Select(origin => origin.AuthorizationId).Distinct())
                {
                    if (!byId.TryGetValue(authorizationId, out var target))
                        throw new InvalidDataException("The retained removal authorization is missing.");
                    DeviceRemovalEvidenceUtil.ValidateAuthorization(payload, target);
                }

                foreach (var origin in payload.Origins)
                {
                    if (!byId.TryGetValue(origin.AuthorizationId, out var target) ||
                        target.DeviceId != payload.RemovedDeviceId ||
                        target.OriginInstanceId != origin.OriginInstanceId ||
                        !Hashing.Verify(target.SignPublicKeyHash, origin.SignPublicKeyHash) ||
                        target.IsActive || target.EndedMembershipEpoch != payload.ResultingMembershipEpoch ||
                        target.RemovalOperationId != envelope.OperationId || target.RemovalOperationHash is null ||
                        !Hashing.Verify(target.RemovalOperationHash, envelope.OperationHash) ||
                        origin.UserKeyEpoch < target.MinimumKeyEpoch ||
                        (target.MaximumKeyEpoch is long targetMaximum && origin.UserKeyEpoch > targetMaximum) ||
                        (target.IsGenesis
                            ? target.StartedMembershipEpoch != 1 || origin.AdditionOperationId is not null ||
                              origin.AdditionOperationHash is not null
                            : !MatchesAdditionEvidence(target, origin)))
                    {
                        throw new InvalidDataException("The retained removal cutoff conflicts with its membership authorization.");
                    }

                    var key = (payload.RemovedDeviceId, origin.OriginInstanceId, origin.UserKeyEpoch);
                    var expected = new UserOriginRemovalCutoff
                    {
                        UserId = user.UId,
                        DeviceId = key.RemovedDeviceId,
                        OriginInstanceId = key.OriginInstanceId,
                        UserKeyEpoch = key.UserKeyEpoch,
                        HighestAcceptedSnapshotRevision = origin.HighestAcceptedSnapshotRevision,
                        HighestAcceptedControlSequence = origin.HighestAcceptedControlSequence,
                        ResultingMembershipEpoch = payload.ResultingMembershipEpoch,
                        AuthorizationId = origin.AuthorizationId,
                        RemovalOperationId = envelope.OperationId,
                        RemovalOperationHash = envelope.OperationHash.ToArray(),
                        CreatedAtUtc = envelope.CreatedAtUtc
                    };
                    if (!expectedCutoffs.TryAdd(key, expected))
                        throw new InvalidDataException("Multiple signed removals claim the same origin key namespace.");

                    if (!cutoffByNamespace.TryGetValue(key, out var retainedCutoff))
                    {
                        findings.Add("RemovalCutoffMissing");
                    }
                    else if (retainedCutoff.Length != 1 || !CutoffMatches(retainedCutoff[0], expected))
                    {
                        findings.Add("RemovalCutoffInvalid");
                    }
                }
            }
            catch (Exception ex) when (ex is InvalidDataException or UnauthorizedAccessException or ArgumentException or JsonException or OverflowException)
            {
                findings.Add("SignedRemovalHistoryInvalid");
                BackendDebugLog.Warning(
                    $"Self diagnostics found invalid signed removal history. UserId={user.UId}, OperationId={operation.OperationId}.",
                    ex,
                    "SelfDiagnostics");
            }
        }

        if (existingCutoffs.Any(row =>
                !expectedCutoffs.ContainsKey((row.DeviceId, row.OriginInstanceId, row.UserKeyEpoch))))
        {
            findings.Add("RemovalCutoffInvalid");
        }

        // Enrollment and tombstone collection require a complete transition chain and
        // one cutoff for EVERY key epoch of EVERY ended installation, not just existing rows.
        try
        {
            TombstoneGarbageCollectionRules.ValidateEvidenceStructure(user.UId, user.KeyEpoch,
                user.MembershipEpoch, rows, expectedCutoffs.Values.ToArray(), []);
        }
        catch (InvalidDataException)
        {
            findings.Add("SignedRemovalHistoryInvalid");
        }

        // Do not judge pending data against damaged membership history. Only the
        // normal, authenticated merge path runs after the retained history passes.
        if (allowRepair && findings.Count == 0 &&
            !operations.Any(operation => operation.OperationType == UserControlOperationType.AccountDeletion &&
                operation.Status != UserControlOperationStatus.Rejected) &&
            await TryMergeKnownPendingAsync(user, lifecycleToken))
        {
            var merged = await RunUnderLifecycleAsync(token, allowRepair: false, lifecycleToken);
            if (!merged.Healthy)
            {
                var current = await _users.GetAndVerifyUserAsync(token, lifecycleToken);
                merged = DescribeRecovery(await AnalyzeRecoveryAsync(token, current, lifecycleToken), merged.Findings);
            }
            return WithRepair(merged, 1, "PendingChangesMerged");
        }

        if (operations.Any(operation => operation.OperationType == UserControlOperationType.AccountDeletion &&
            operation.Status != UserControlOperationStatus.Rejected)) findings.Add("RecoveryBlockedAccountDeletion");
        if (operations.Any(operation => operation.Status == UserControlOperationStatus.StoredPending))
            findings.Add("RecoveryRiskPendingOperations");
        var snapshotEvidence = await _snapshots.ListForUserAsync(user.UId, lifecycleToken);
        if (snapshotEvidence.Any(snapshot => snapshot.Status is
                UserSyncSnapshotStatus.Pending or UserSyncSnapshotStatus.RecoveryCandidate or UserSyncSnapshotStatus.IsolatedFork) ||
            (await _knowledge.ListForUserAsync(user.UId, lifecycleToken)).Any(row => row.HighestStoredRevision > row.HighestMergedRevision &&
                !snapshotEvidence.Any(snapshot => snapshot.Status == UserSyncSnapshotStatus.RetiredForkEvidence &&
                    snapshot.OriginDeviceId == row.OriginDeviceId && snapshot.OriginInstanceId == row.OriginInstanceId &&
                    snapshot.UserKeyEpoch == row.UserKeyEpoch)))
            findings.Add("RecoveryRiskUnmergedData");
        var recoveryLinks = await _userDevices.ListByUserAsync(user.UId, lifecycleToken);
        if ((await _enrollmentCommits.ListForUserAsync(user.UId, lifecycleToken)).Any(commit =>
            (commit.Status is DeviceEnrollmentCommitStatus.PendingTransfer or DeviceEnrollmentCommitStatus.TransferFailed) &&
            !recoveryLinks.Any(link => link.DeviceId == commit.TargetDeviceId && link.IsDeleted && link.IsIntegrityValid())))
            findings.Add("RecoveryRiskEnrollment");

        if (allowRepair && findings.SetEquals(["ControlSequenceInvalid"]) && state is not null)
        {
            var highest = await _operations.GetHighestOriginSequenceAsync(user.UId, _identity.LocalDeviceId, _identity.OriginInstanceId, lifecycleToken);
            if (highest < long.MaxValue - 1)
            {
                await RepairControlSequenceAsync(state, highest, lifecycleToken);
                var verified = await RunUnderLifecycleAsync(token, allowRepair: false, lifecycleToken);
                return WithRepair(verified, 1, "ControlSequenceRepaired");
            }
        }

        if (allowRepair && findings.Any(code => code is "RemovalCutoffInvalid" or "RemovalCutoffMissing") &&
            findings.All(code => code is "RemovalCutoffInvalid" or "RemovalCutoffMissing" or
                "RecoveryRiskPendingOperations" or "RecoveryRiskUnmergedData" or "RecoveryRiskEnrollment"))
        {
            await ReplaceRemovalCutoffsAsync(existingCutoffs, expectedCutoffs.Values.ToArray(), lifecycleToken);
            // The repaired signed barriers can now authorize a previously blocked merge.
            await TryMergeKnownPendingAsync(user, lifecycleToken);
            var repaired = await RunUnderLifecycleAsync(token, allowRepair: false, lifecycleToken);
            if (!repaired.Healthy)
            {
                var current = await _users.GetAndVerifyUserAsync(token, lifecycleToken);
                repaired = DescribeRecovery(await AnalyzeRecoveryAsync(token, current, lifecycleToken), repaired.Findings);
            }
            return WithRepair(repaired, Math.Max(1, expectedCutoffs.Count), "RemovalCutoffsRebuilt");
        }
        var publicationState = await _syncStates.GetAsync(user.UId, lifecycleToken);
        if (publicationState is not null && (publicationState.NextOriginRevision <= 0 || publicationState.NextOriginRevision >= long.MaxValue - 1))
            findings.Add("RecoveryRiskCounterMetadata");
        if (findings.Count != 0)
            return await CompleteHistoryRepairAsync(token, user, findings, allowRepair, lifecycleToken);

        var metadataRepairCount = await RepairRemovedDeviceMetadataAsync(token, user.UId, lifecycleToken);
        return new SelfDiagnosticsResultResponse
        {
            Healthy = true,
            RepairedCount = metadataRepairCount,
            Findings = metadataRepairCount == 0 ? [] : ["RemovedDeviceMetadataCleaned"]
        };
    }


    private async Task<int> RepairRemovedDeviceMetadataAsync(Guid token, Guid userId, CancellationToken ct, bool includeUnprovenRemoteMetadata = false)
    {
        var authorizations = await _authorizations.ListForUserAsync(userId, ct);
        var links = await _userDevices.ListByUserAsync(userId, ct);
        var activeDeviceIds = authorizations.Where(row => row.IsActive).Select(row => row.DeviceId).ToHashSet();
        activeDeviceIds.Add(_identity.LocalDeviceId);

        using var bundle = await _userDataReader.GetLoadAndVerifyUserDataBundleAsync(token, ct);
        var staleDevices = bundle.UserDevicesData.Devices
            .Where(device => !activeDeviceIds.Contains(device.Id) &&
                             (includeUnprovenRemoteMetadata || HasVerifiedRemovalEvidence(device.Id, authorizations, links, bundle.UserDevicesData)))
            .ToArray();
        if (staleDevices.Length == 0)
            return 0;

        var staleDeviceIds = staleDevices.Select(device => device.Id).ToHashSet();
        _versionClock.Observe(staleDevices.Select(device => device.Version)
            .Concat(bundle.UserDevicesData.DeletedDevices
                .Where(deleted => staleDeviceIds.Contains(deleted.Id))
                .Select(deleted => deleted.Version)));

        var repairs = staleDevices
            .Select(device => new
            {
                Device = device,
                DeletedAt = ResolveRemovalTime(device.Id, authorizations, links, bundle.UserDevicesData),
                Version = _versionClock.Next()
            })
            .ToArray();

        foreach (var repair in repairs)
        {
            TombstoneCleanupUtil.AddOrUpdateDeletedUserDevice(
                bundle.UserDevicesData,
                repair.Device.Id,
                repair.DeletedAt,
                repair.Version);
            repair.Device.Dispose();
            bundle.UserDevicesData.Devices.Remove(repair.Device);
        }

        await _userDataWriter.UpdateUserDataBundleAsync(bundle, token, UserDataBlobKind.Devices, true, ct);
        BackendDebugLog.Info(
            $"Removed stale encrypted metadata for {repairs.Length} previously disconnected device(s). UserId={userId}.",
            "SelfDiagnostics");
        return repairs.Length;
    }


    private bool HasVerifiedRemovalEvidence(
        Guid deviceId,
        IReadOnlyList<UserMembershipAuthorization> authorizations,
        IReadOnlyList<UserDevice> links,
        UserDevicesData userDevicesData)
    {
        if (userDevicesData.DeletedDevices.Any(deleted => deleted.Id == deviceId))
            return true;
        if (authorizations.Any(row => row.DeviceId == deviceId && !row.IsActive &&
                                      (row.EndedMembershipEpoch.HasValue || row.RemovalOperationId.HasValue ||
                                       row.EndedAtUtc.HasValue)))
            return true;
        return links.Any(link => link.DeviceId == deviceId && link.IsDeleted && link.IsIntegrityValid());
    }


    private DateTimeOffset ResolveRemovalTime(
        Guid deviceId,
        IReadOnlyList<UserMembershipAuthorization> authorizations,
        IReadOnlyList<UserDevice> links,
        UserDevicesData userDevicesData)
    {
        var candidates = authorizations
            .Where(row => row.DeviceId == deviceId && !row.IsActive && row.EndedAtUtc.HasValue)
            .Select(row => row.EndedAtUtc!.Value)
            .Concat(links.Where(link => link.DeviceId == deviceId && link.IsDeleted && link.DeletedAt.HasValue &&
                                        link.IsIntegrityValid())
                .Select(link => link.DeletedAt!.Value))
            .Concat(userDevicesData.DeletedDevices.Where(deleted => deleted.Id == deviceId)
                .Select(deleted => deleted.DeletedAt))
            .ToArray();
        return candidates.Length == 0 ? DateTimeOffset.UtcNow : candidates.Max();
    }


    private bool OperationMatches(UserControlOperation operation, UserControlOperationEnvelope envelope) =>
        operation.OperationId == envelope.OperationId && operation.UserId == envelope.UserId &&
        operation.OperationType == envelope.OperationType &&
        operation.OriginDeviceId == envelope.OriginDeviceId &&
        operation.OriginInstanceId == envelope.OriginInstanceId &&
        operation.OriginSequence == envelope.OriginSequence &&
        operation.PreviousKeyEpoch == envelope.PreviousKeyEpoch &&
        operation.ResultingKeyEpoch == envelope.ResultingKeyEpoch &&
        operation.PreviousMembershipEpoch == envelope.PreviousMembershipEpoch &&
        operation.ResultingMembershipEpoch == envelope.ResultingMembershipEpoch &&
        Hashing.Verify(operation.PayloadHash, envelope.PayloadHash) &&
        Hashing.Verify(operation.OperationHash, envelope.OperationHash) &&
        operation.OriginSignPublicKey.SequenceEqual(envelope.OriginSignPublicKey) &&
        operation.OriginSignature.SequenceEqual(envelope.OriginSignature);


    private bool AdditionMatches(UserMembershipAuthorization row, UserControlOperationEnvelope envelope)
    {
        try
        {
            var payload = UserControlOperationEnvelopeUtil.DeserializeDeviceAdditionPayload(envelope.OperationPayload);
            return payload.UserId == row.UserId && payload.NewDeviceId == row.DeviceId &&
                payload.NewOriginInstanceId == row.OriginInstanceId &&
                payload.ResultingMembershipEpoch == row.StartedMembershipEpoch &&
                payload.PreviousMembershipEpoch == envelope.PreviousMembershipEpoch &&
                payload.KeyEpoch == row.MinimumKeyEpoch && payload.KeyEpoch == envelope.PreviousKeyEpoch &&
                envelope.ResultingKeyEpoch == envelope.PreviousKeyEpoch &&
                payload.SignPublicKey.SequenceEqual(row.SignPublicKey) &&
                Hashing.Verify(row.AgreementPublicKeyHash, Hashing.SHA256Hash(payload.AgreementPublicKey)) &&
                string.Equals(SyncIdentityUtil.NormalizeFingerprint(payload.TlsCertFingerprint),
                    SyncIdentityUtil.NormalizeFingerprint(row.TlsCertFingerprint), StringComparison.Ordinal) &&
                payload.DeviceType == row.DeviceType;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }


    private bool MatchesAdditionEvidence(
        UserMembershipAuthorization target,
        DeviceRemovalOriginCutoffPayload origin) =>
        target.AdditionOperationId is Guid additionId && additionId == target.AuthorizationId &&
        target.AdditionOperationHash is { Length: SyncConstants.SyncDeltaPayloadHashBytes } additionHash &&
        origin.AdditionOperationId == additionId &&
        origin.AdditionOperationHash is { Length: SyncConstants.SyncDeltaPayloadHashBytes } originHash &&
        Hashing.Verify(originHash, additionHash);


    private bool CutoffMatches(UserOriginRemovalCutoff actual, UserOriginRemovalCutoff expected) =>
        actual.CutoffId != Guid.Empty && actual.CreatedAtUtc == expected.CreatedAtUtc &&
        actual.UserId == expected.UserId && actual.DeviceId == expected.DeviceId &&
        actual.OriginInstanceId == expected.OriginInstanceId && actual.UserKeyEpoch == expected.UserKeyEpoch &&
        actual.AuthorizationId == expected.AuthorizationId &&
        actual.ResultingMembershipEpoch == expected.ResultingMembershipEpoch &&
        actual.RemovalOperationId == expected.RemovalOperationId &&
        actual.HighestAcceptedSnapshotRevision == expected.HighestAcceptedSnapshotRevision &&
        actual.HighestAcceptedControlSequence == expected.HighestAcceptedControlSequence &&
        Hashing.Verify(actual.RemovalOperationHash, expected.RemovalOperationHash);


    private bool FingerprintsMatch(string first, string second)
    {
        try { return SyncIdentityUtil.NormalizeFingerprint(first) == SyncIdentityUtil.NormalizeFingerprint(second); }
        catch (InvalidDataException) { return false; }
    }


    private async Task<Guid> StageRecoveryJournalAsync(UserRecoveryJournalSnapshot snapshot, long targetKeyEpoch, bool confirmed, CancellationToken ct)
    {
        snapshot.JournalId = Guid.NewGuid();
        snapshot.CreatedAtUtc = DateTimeOffset.UtcNow;
        snapshot.TargetKeyEpoch = targetKeyEpoch;
        snapshot.Confirmed = confirmed;
        var bytes = JsonSerializer.SerializeToUtf8Bytes(snapshot, BackendJsonSerializerContext.Default.UserRecoveryJournalSnapshot);
        try { return await _recoveryJournal.StageAsync(snapshot.User.UId, bytes, ct); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }


    private async Task<bool> TryMergeKnownPendingAsync(User user, CancellationToken ct)
    {
        var pending = (await _snapshots.ListForUserAsync(user.UId, ct)).Where(snapshot => snapshot.UserKeyEpoch == user.KeyEpoch &&
            snapshot.Status is UserSyncSnapshotStatus.Pending or UserSyncSnapshotStatus.RecoveryCandidate).ToArray();
        if (pending.Length == 0) return false;
        try
        {
            foreach (var row in pending)
            {
                var envelope = JsonSerializer.Deserialize(row.EnvelopePayload, BackendJsonSerializerContext.Default.UserSnapshotEnvelope);
                if (envelope is null || envelope.UserId != user.UId || envelope.UserKeyEpoch != user.KeyEpoch ||
                    envelope.MembershipEpoch > user.MembershipEpoch || envelope.OriginDeviceId != row.OriginDeviceId ||
                    envelope.OriginInstanceId != row.OriginInstanceId || envelope.OriginRevision != row.OriginRevision ||
                    !Hashing.Verify(row.SnapshotHash, envelope.SnapshotHash)) return false;
                await _membershipVerifier.VerifySnapshotAuthorAsync(envelope, ct);
            }
            if (!_keyResolver.TryResolve(user, out var key, out var confidence) || key is null) return false;
            using (key) return await _snapshotMerge.TryMergePendingUnderLifecycleAsync(user.UId, key, confidence, ct);
        }
        catch (Exception ex) when (ex is InvalidDataException or UnauthorizedAccessException or ArgumentException or JsonException or OverflowException)
        {
            // Preserve unresolved evidence. A local history problem must not become
            // a false accusation or automatic penalty against a connected device.
            BackendDebugLog.Warning($"Pending evidence needs recovery review. UserId={user.UId}.", ex, "SelfDiagnostics");
            _uow.DiscardPendingWrites();
            return false;
        }
    }


    private async Task<SelfDiagnosticsRecoveryPlan> AnalyzeRecoveryAsync(Guid token, User user, CancellationToken ct)
    {
        var rows = await _authorizations.ListForUserAsync(user.UId, ct);
        var links = await _userDevices.ListByUserAsync(user.UId, ct);
        var local = await _localLinks.GetAsync(user.UId, ct);
        var archive = new UserRecoveryJournalSnapshot
        {
            User = new DeviceEnrollmentUserSnapshot
            {
                UId = user.UId, UsernameHash = user.UsernameHash.ToArray(), UsernameSalt = user.UsernameSalt.ToArray(),
                PasswordSalt = user.PasswordSalt.ToArray(), GeneralUserDataVersion = user.GetGeneralUserDataVersion(),
                EncryptedPayload = user.EncryptedPayload.ToArray(),
                EncryptedGeneralUserDataPayload = user.EncryptedGeneralUserDataPayload.ToArray(),
                EncryptedUserPasswordsDataPayload = user.EncryptedUserPasswordsDataPayload.ToArray(),
                EncryptedUserDevicesDataPayload = user.EncryptedUserDevicesDataPayload.ToArray(),
                KeyEpoch = user.KeyEpoch, MembershipEpoch = user.MembershipEpoch,
                LastModifiedAt = user.LastModifiedAt, UserDataLastModifiedAt = user.UserDataLastModifiedAt,
                GeneralUserDataLastModifiedAt = user.GeneralUserDataLastModifiedAt,
                UserPasswordsDataLastModifiedAt = user.UserPasswordsDataLastModifiedAt,
                UserDevicesDataLastModifiedAt = user.UserDevicesDataLastModifiedAt, IntegrityHash = user.IntegrityHash.ToArray()
            },
            SavedKey = user.SavedKey?.ToArray(), HasLocalLink = local is not null,
            LocalDeviceIdentityId = local?.LocalDeviceIdentityId ?? Guid.Empty,
            LocalSyncOn = local?.IsSyncOn ?? false, LocalLinkIntegrityHash = local?.IntegrityHash.ToArray() ?? [],
            Authorizations = rows.OrderBy(row => row.AuthorizationId).ToList(),
            DeviceLinks = links.OrderBy(link => link.DeviceId).Select(link => new DeviceEnrollmentUserDeviceSnapshot
            {
                UserId = link.UserId, DeviceId = link.DeviceId, IsSyncOn = link.IsSyncOn,
                IsDeleted = link.IsDeleted, DeletedAt = link.DeletedAt, LastModifiedAt = link.LastModifiedAt,
                IntegrityHash = link.IntegrityHash.ToArray()
            }).ToList(),
            Operations = (await _operations.ListForUserAsync(user.UId, ct)).OrderBy(row => row.OperationId).ToList(),
            Cutoffs = (await _cutoffs.ListForUserAsync(user.UId, ct)).OrderBy(row => row.CutoffId).ToList(),
            Snapshots = (await _snapshots.ListForUserAsync(user.UId, ct)).OrderBy(row => row.Id).ToList(),
            Knowledge = (await _knowledge.ListForUserAsync(user.UId, ct)).OrderBy(row => row.OriginDeviceId)
                .ThenBy(row => row.OriginInstanceId).ThenBy(row => row.UserKeyEpoch).ToList(),
            EnrollmentCommits = (await _enrollmentCommits.ListForUserAsync(user.UId, ct)).OrderBy(row => row.CommitId).ToList(),
            Faults = (await _faults.ListForUserAsync(user.UId, ct)).OrderBy(row => row.Id).ToList(),
            ControlState = await _states.GetAsync(user.UId, ct), SyncState = await _syncStates.GetAsync(user.UId, ct),
            Checkpoint = await _checkpoints.GetAsync(user.UId, ct)
        };
        var plan = new SelfDiagnosticsRecoveryPlan { Archive = archive };
        if (await _deletionBarriers.ExistsAsync(user.UId, ct) || archive.Operations.Any(operation =>
            operation.OperationType == UserControlOperationType.AccountDeletion && operation.Status != UserControlOperationStatus.Rejected))
            plan.Blockers.Add("RecoveryBlockedAccountDeletion");

        var peers = rows.Where(row => row.IsActive && row.DeviceId != _identity.LocalDeviceId).Select(row => row.DeviceId)
            .Concat(links.Where(link => !link.IsDeleted && link.DeviceId != _identity.LocalDeviceId).Select(link => link.DeviceId)).ToHashSet();
        try
        {
            using var bundle = await _userDataReader.GetAndVerifyUserDataBundleAsync(user, token, ct);
            try { UserLoginIdentityMetadataUtil.Verify(user, bundle.GeneralUserData); }
            catch (InvalidDataException) { plan.Blockers.Add("RecoveryBlockedLoginMetadata"); }
            foreach (var device in bundle.UserDevicesData.Devices.Where(device => device.Id != _identity.LocalDeviceId))
                if (!links.Any(link => link.DeviceId == device.Id && link.IsDeleted && link.IsIntegrityValid()) &&
                    !bundle.UserDevicesData.DeletedDevices.Any(deleted => deleted.Id == device.Id))
                    peers.Add(device.Id);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            plan.Blockers.Add("RecoveryBlockedDataVerification");
            BackendDebugLog.Warning($"Recovery cannot verify encrypted profile data. UserId={user.UId}.", ex, "SelfDiagnostics");
        }
        plan.AffectedDevices = peers.Count;
        if (peers.Count > 0) plan.Risks.Add("RecoveryRiskOtherDevices");
        if (links.Any(link => !link.IsIntegrityValid())) plan.Risks.Add("RecoveryRiskDeviceRecords");
        var own = rows.Where(row => row.IsActive && row.DeviceId == _identity.LocalDeviceId && row.OriginInstanceId == _identity.OriginInstanceId).ToArray();
        var localMatches = false;
        try
        {
            localMatches = local is not null && local.IsIntegrityValid() && local.LocalDeviceIdentityId == _identity.LocalDeviceId &&
                own.Length == 1 && own[0].AuthorizationId != Guid.Empty && own[0].MinimumKeyEpoch > 0 &&
                own[0].MinimumKeyEpoch <= user.KeyEpoch && own[0].MaximumKeyEpoch is null &&
                own[0].SignPublicKey.SequenceEqual(_identity.SignPublicKey) &&
                Hashing.Verify(own[0].SignPublicKeyHash, Hashing.SHA256Hash(_identity.SignPublicKey)) &&
                Hashing.Verify(own[0].AgreementPublicKeyHash, Hashing.SHA256Hash(_identity.AgreementPublicKey)) &&
                FingerprintsMatch(own[0].TlsCertFingerprint, _identity.FingerprintHex) &&
                own[0].DeviceType == _identity.DeviceType;
        }
        catch (ArgumentException) { }
        if (!localMatches) plan.Risks.Add("RecoveryRiskLocalMembership");
        try
        {
            await _membershipVerifier.VerifyLocalInstallationAsync(user.UId, user.KeyEpoch, user.MembershipEpoch, ct);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            plan.Blockers.Add("RecoveryBlockedLocalAuthorization");
        }
        if (archive.Operations.Any(operation => operation.Status == UserControlOperationStatus.StoredPending))
            plan.Risks.Add("RecoveryRiskPendingOperations");
        var state = archive.ControlState;
        var membershipConflict = archive.Operations.Any(operation => operation.OperationId == state?.ConflictingOperationId &&
            operation.OperationType is UserControlOperationType.DeviceAddition or UserControlOperationType.DeviceRemoval);
        var activeFaults = archive.Faults.Where(fault => fault.Status is not (UserSyncHealthStatus.Recovered or UserSyncHealthStatus.Superseded or UserSyncHealthStatus.Healthy)).ToArray();
        if (state?.HasConflict == true || activeFaults.Any(UserSyncFaultPolicy.IsTerminal) ||
            archive.Snapshots.Any(snapshot => snapshot.Status is UserSyncSnapshotStatus.IsolatedFork or UserSyncSnapshotStatus.RetiredForkEvidence) ||
            archive.Operations.Any(operation => operation.Status == UserControlOperationStatus.Quarantined))
            plan.Blockers.Add("RecoveryBlockedTerminalConflict");
        if ((state?.HasConflict == true && !membershipConflict) ||
            archive.Operations.Any(operation => operation.OperationType == UserControlOperationType.KeyEpochReplacement &&
                operation.Status is not (UserControlOperationStatus.Applied or UserControlOperationStatus.Rejected)) ||
            activeFaults.Any(fault => fault.Scope == UserSyncFaultScope.ControlPlane && fault.Kind != UserSyncFaultKind.MembershipConflict))
            plan.Risks.Add("RecoveryRiskControlConflict");
        if (activeFaults.Any(fault => fault.Scope is not (UserSyncFaultScope.Database or UserSyncFaultScope.ControlPlane) &&
            (fault.BlocksPublishing || fault.BlocksMerge || fault.BlocksLogin || fault.BlocksGarbageCollection || fault.BlocksLifecycle)))
            plan.Risks.Add("RecoveryRiskSyncFault");
        if (activeFaults.Any(fault => fault.Scope == UserSyncFaultScope.Database))
            plan.Blockers.Add("RecoveryBlockedDatabase");
        plan.PendingSnapshots = archive.Snapshots.Count(snapshot => snapshot.Status is UserSyncSnapshotStatus.Pending or
            UserSyncSnapshotStatus.RecoveryCandidate or UserSyncSnapshotStatus.IsolatedFork);
        if (plan.PendingSnapshots > 0 || archive.Knowledge.Any(item => item.HighestStoredRevision > item.HighestMergedRevision))
            plan.Risks.Add("RecoveryRiskUnmergedData");
        if (archive.EnrollmentCommits.Any(commit => (commit.Status is DeviceEnrollmentCommitStatus.PendingTransfer or DeviceEnrollmentCommitStatus.TransferFailed) &&
            !links.Any(link => link.DeviceId == commit.TargetDeviceId && link.IsDeleted && link.IsIntegrityValid())))
            plan.Risks.Add("RecoveryRiskEnrollment");
        if (!_keyResolver.TryResolve(user, out var key, out var confidence) || key is null)
            plan.Blockers.Add("RecoveryBlockedKeyUnavailable");
        else
        {
            using (key)
            {
                var health = await _canonicalHealth.VerifyAsync(user, key, confidence, recordFault: false, ct: ct);
                if (!health.CheckpointVerified) plan.Risks.Add("RecoveryRiskCheckpoint");
            }
        }
        plan.MaximumKeyEpoch = archive.Operations.SelectMany(operation => new[] { operation.PreviousKeyEpoch, operation.ResultingKeyEpoch })
            .Concat(rows.SelectMany(row => new[] { row.MinimumKeyEpoch, row.MaximumKeyEpoch ?? 0 }))
            .Concat(archive.Snapshots.Select(row => row.UserKeyEpoch)).Concat(archive.Knowledge.Select(row => row.UserKeyEpoch))
            .Concat(archive.Cutoffs.Select(row => row.UserKeyEpoch)).Concat(archive.Faults.Select(row => row.KeyEpoch ?? 0))
            .Append(state?.AppliedKeyEpoch ?? 0).Append(user.KeyEpoch).Max();
        plan.HighestLocalSequence = archive.Operations.Where(operation => operation.OriginDeviceId == _identity.LocalDeviceId &&
            operation.OriginInstanceId == _identity.OriginInstanceId).Select(operation => operation.OriginSequence).DefaultIfEmpty(0).Max();
        // Corrupt row metadata must not hide a higher, genuinely signed namespace,
        // or permanently veto recovery by claiming an unsigned maximum counter.
        var signedKeyEpoch = user.KeyEpoch;
        var signedSequence = 0L;
        if (archive.Checkpoint is { } checkpoint)
        {
            try
            {
                UserCanonicalCheckpointUtil.VerifyAuthenticity(checkpoint, user.UId, _identity);
                signedKeyEpoch = Math.Max(signedKeyEpoch, checkpoint.KeyEpoch);
            }
            catch (InvalidDataException) { }
        }
        byte[]? ResolveRetainedSigningKey(Guid deviceId, Guid originId)
        {
            if (deviceId == _identity.LocalDeviceId && originId == _identity.OriginInstanceId)
                return _identity.SignPublicKey;
            var matching = rows.Where(row => row.DeviceId == deviceId && row.OriginInstanceId == originId &&
                Hashing.Verify(row.SignPublicKeyHash, Hashing.SHA256Hash(row.SignPublicKey))).Take(2).ToArray();
            return matching.Length == 1 ? matching[0].SignPublicKey : null;
        }
        foreach (var operation in archive.Operations)
        {
            try
            {
                var envelope = UserControlOperationEnvelopeUtil.Deserialize(operation.EnvelopePayload);
                if (envelope.UserId != user.UId) continue;
                var signingKey = ResolveRetainedSigningKey(envelope.OriginDeviceId, envelope.OriginInstanceId);
                if (signingKey is null) continue;
                UserControlOperationEnvelopeUtil.VerifyWithSigningKey(envelope, signingKey);
                signedKeyEpoch = Math.Max(signedKeyEpoch, Math.Max(envelope.PreviousKeyEpoch, envelope.ResultingKeyEpoch));
                if (envelope.OriginDeviceId == _identity.LocalDeviceId && envelope.OriginInstanceId == _identity.OriginInstanceId)
                    signedSequence = Math.Max(signedSequence, envelope.OriginSequence);
            }
            catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException or OverflowException) { }
        }
        foreach (var snapshot in archive.Snapshots)
        {
            try
            {
                var envelope = JsonSerializer.Deserialize(snapshot.EnvelopePayload, BackendJsonSerializerContext.Default.UserSnapshotEnvelope);
                if (envelope is null || envelope.UserId != user.UId) continue;
                var signingKey = ResolveRetainedSigningKey(envelope.OriginDeviceId, envelope.OriginInstanceId);
                if (signingKey is null) continue;
                UserSnapshotEnvelopeUtil.VerifyWithSigningKey(envelope, signingKey);
                signedKeyEpoch = Math.Max(signedKeyEpoch, envelope.UserKeyEpoch);
            }
            catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException or OverflowException) { }
        }
        if ((plan.MaximumKeyEpoch == long.MaxValue && signedKeyEpoch < long.MaxValue) ||
            (plan.HighestLocalSequence >= long.MaxValue - 1 && signedSequence < long.MaxValue - 1) ||
            (state is not null && state.NextOriginSequence >= long.MaxValue - 1) ||
            (archive.SyncState is { } counterSync && (counterSync.NextOriginRevision <= 0 || counterSync.NextOriginRevision >= long.MaxValue - 1)) ||
            archive.EnrollmentCommits.Any(commit => commit.Version < 0 || commit.Version == long.MaxValue) ||
            (archive.Checkpoint is { } counterCheckpoint && (counterCheckpoint.CheckpointSequence <= 0 || counterCheckpoint.CheckpointSequence >= long.MaxValue - 1)))
            plan.Risks.Add("RecoveryRiskCounterMetadata");
        plan.MaximumKeyEpoch = plan.MaximumKeyEpoch == long.MaxValue && signedKeyEpoch < long.MaxValue
            ? signedKeyEpoch : Math.Max(plan.MaximumKeyEpoch, signedKeyEpoch);
        plan.HighestLocalSequence = plan.HighestLocalSequence >= long.MaxValue - 1 && signedSequence < long.MaxValue - 1
            ? signedSequence : Math.Max(plan.HighestLocalSequence, signedSequence);
        if (plan.MaximumKeyEpoch == long.MaxValue || plan.HighestLocalSequence >= long.MaxValue - 1)
            plan.Blockers.Add("RecoveryBlockedEpochExhausted");
        UtcDateTimeUtil.NormalizeObjectGraph(archive, BackendJsonSerializerContext.Default.UserRecoveryJournalSnapshot);
        // Retain the exact archive for the journal, but do not expire approval when
        // background services only re-observe the same evidence or reschedule a retry.
        plan.PlanId = SelfDiagnosticsRecoveryPlanFingerprint.Calculate(plan, token, _identity.LocalDeviceId, _identity.OriginInstanceId);
        foreach (var code in plan.Blockers.Concat(plan.Risks))
            BackendDebugLog.Info($"Recovery assessment. UserId={user.UId}, Reason={code}.", "SelfDiagnostics");
        return plan;
    }

    private readonly IUserRepository _userRepository;
    private readonly IUnitOfWork _uow;
    private readonly IUserRevisionKnowledgeRepository _knowledge;
    private readonly IUserSyncSnapshotRepository _snapshots;
    private readonly IUserSyncStateRepository _syncStates;
    private readonly IDeviceEnrollmentCommitRepository _enrollmentCommits;
    private readonly IUserSyncKeyResolverService _keyResolver;
    private readonly IUserCanonicalHealthService _canonicalHealth;
    private readonly IUserLoginIdentityProjectionService _loginIdentities;
    private readonly IDeletedUserBarrierRepository _deletionBarriers;
    private readonly IUserSyncFaultRepository _faults;
    private readonly IUserRecoveryJournalService _recoveryJournal;
    private readonly IUserCanonicalCheckpointRepository _checkpoints;
    private readonly IUserSnapshotMergeCoordinator _snapshotMerge;
    private readonly IUserMembershipAuthorizationService _membershipVerifier;
    private readonly ICredentialVerificationService _credentialVerification;

    private SelfDiagnosticsResultResponse WithRepair(SelfDiagnosticsResultResponse result, int count, string code) => new()
    {
        Healthy = result.Healthy, RepairedCount = result.RepairedCount + count,
        Findings = new[] { code }.Concat(result.Findings).Distinct().Take(32).ToArray(),
        RecoveryPlanId = result.RecoveryPlanId, RecoveryRisks = result.RecoveryRisks,
        RecoveryAffectedDevices = result.RecoveryAffectedDevices, RecoveryPendingSnapshots = result.RecoveryPendingSnapshots,
        RecoveryJournalId = result.RecoveryJournalId
    };


    private async Task ReplaceRemovalCutoffsAsync(IReadOnlyList<UserOriginRemovalCutoff> existing,
        IReadOnlyList<UserOriginRemovalCutoff> expected, CancellationToken ct)
    {
        await using var transaction = await _uow.BeginTransactionAsync(ct);
        try
        {
            _cutoffs.DeleteRange(existing);
            await _uow.FlushWritesAsync(ct);
            foreach (var cutoff in expected) await _cutoffs.AddAsync(cutoff, ct);
            await _uow.FlushWritesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            _uow.DiscardPendingWrites();
            throw;
        }
    }


    private async Task RepairControlSequenceAsync(UserControlState state, long highest, CancellationToken ct)
    {
        await using var transaction = await _uow.BeginTransactionAsync(ct);
        try
        {
            state.LocalOriginInstanceId = _identity.OriginInstanceId;
            state.NextOriginSequence = Math.Max(1, highest + 1);
            state.LastUpdatedAtUtc = DateTimeOffset.UtcNow;
            _states.Update(state);
            await _uow.FlushWritesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            _uow.DiscardPendingWrites();
            throw;
        }
    }


    private SelfDiagnosticsResultResponse DescribeRecovery(SelfDiagnosticsRecoveryPlan plan, IEnumerable<string> findings) => new()
    {
        Healthy = false,
        Findings = findings.Concat(plan.Blockers).Concat(plan.Risks).Distinct().Take(32).ToArray(),
        RecoveryPlanId = plan.CanRecover ? plan.PlanId : null,
        RecoveryRisks = plan.Risks.ToArray(), RecoveryAffectedDevices = plan.AffectedDevices,
        RecoveryPendingSnapshots = plan.PendingSnapshots
    };


    private async Task<SelfDiagnosticsResultResponse> CompleteHistoryRepairAsync(
        Guid token, User user, HashSet<string> findings, bool allowRepair, CancellationToken ct)
    {
        if (!allowRepair) return new SelfDiagnosticsResultResponse { Healthy = false, Findings = findings.ToArray() };
        var plan = await AnalyzeRecoveryAsync(token, user, ct);
        if (plan.CanRecover && plan.Risks.Count == 0)
            return await RecoverProfileAsync(token, user, plan, confirmed: false, ct);
        return DescribeRecovery(plan, findings.Append("HistoryResetNotSafe"));
    }


    public async Task<SelfDiagnosticsResultResponse> ConfirmRepairAsync(Guid token, string planId, byte[] masterPassword, CancellationToken ct = default)
    {
        if (masterPassword is null || masterPassword.Length == 0 || masterPassword.Length > 4096) throw new InvalidInputException();
        if (planId is null || planId.Length != 64 || !planId.All(Uri.IsHexDigit)) throw new InvalidInputException();
        var userId = (await _users.GetAndVerifyUserAsync(token, ct)).UId;
        return await ExecuteWithRuntimeRefreshAsync(userId, async inner =>
        {
            var user = await _users.GetAndVerifyUserAsync(token, inner);
            var plan = await AnalyzeRecoveryAsync(token, user, inner);
            if (!plan.CanRecover) return DescribeRecovery(plan, ["HistoryResetNotSafe"]);
            if (!Hashing.Verify(Convert.FromHexString(plan.PlanId), Convert.FromHexString(planId)))
            {
                BackendDebugLog.Info($"Recovery confirmation needs renewed review because the evidence changed. UserId={user.UId}.", "SelfDiagnostics");
                var current = await RunUnderLifecycleAsync(token, allowRepair: false, inner);
                if (current.Healthy)
                {
                    current.Findings = current.Findings.Append("RecoveryPlanChanged").ToArray();
                    return current;
                }
                return DescribeRecovery(plan, ["RecoveryPlanChanged"]);
            }
            if (!_credentialVerification.IsPasswordValid(token, masterPassword, user.PasswordSalt))
                return DescribeRecovery(plan, ["RecoveryPasswordInvalid"]);
            return await RecoverProfileAsync(token, user, plan, confirmed: true, inner);
        }, ct);
    }


    private async Task<SelfDiagnosticsResultResponse> RecoverProfileAsync(
        Guid token, User user, SelfDiagnosticsRecoveryPlan plan, bool confirmed, CancellationToken ct)
    {
        Guid journalId;
        try { journalId = await ApplyHistoryResetAsync(token, user, plan, confirmed, ct); }
        catch (RecoveryJournalPersistenceException ex)
        {
            BackendDebugLog.Warning($"Recovery journal could not be verified. History was not reset. UserId={user.UId}.", ex, "SelfDiagnostics");
            plan.Blockers.Add("RecoveryBlockedJournal");
            return DescribeRecovery(plan, ["HistoryResetNotSafe"]);
        }
        try
        {
            if (confirmed) await RepairRemovedDeviceMetadataAsync(token, user.UId, ct, includeUnprovenRemoteMetadata: true);
            var verified = await RunUnderLifecycleAsync(token, allowRepair: false, ct);
            if (verified.Healthy)
            {
                verified.RecoveryJournalId = await _recoveryJournal.CompleteAsync(journalId, ct) ? journalId : null;
                verified.Findings = verified.Findings.Append(verified.RecoveryJournalId is null ? "RecoveryJournalCleaned" : "RecoveryJournalRetained").ToArray();
            }
            else verified.RecoveryJournalId = journalId;
            return WithRepair(verified, 1, confirmed ? "ConfirmedHistoryRecovery" : "SingleDeviceHistoryReset");
        }
        catch (Exception ex)
        {
            throw new MutationPartiallyCommittedException(
                $"Profile history was recovered, but follow-up verification or cleanup did not complete. Recovery journal {journalId:N} remains inside the protected database if still needed.", innerException: ex);
        }
    }


    private async Task<SelfDiagnosticsResultResponse> ExecuteWithRuntimeRefreshAsync(
        Guid userId, Func<CancellationToken, Task<SelfDiagnosticsResultResponse>> action, CancellationToken ct)
    {
        _historyResetCommitted = false;
        SelfDiagnosticsResultResponse result;
        try
        {
            result = await _lifecycle.ExecuteAsync(userId, action, ct);
        }
        catch
        {
            // A cleanup failure can occur after the reset committed. Reconcile
            // the runtime even then, preserving the original operation error.
            try { await RefreshRuntimeAfterResetAsync(); }
            catch (Exception ex)
            {
                BackendDebugLog.Warning($"Synchronization runtime refresh also failed after recovery. UserId={userId}.", ex, "SelfDiagnostics");
            }
            throw;
        }
        await RefreshRuntimeAfterResetAsync();
        return result;
    }


    private async Task RefreshRuntimeAfterResetAsync()
    {
        if (!_historyResetCommitted) return;
        try
        {
            // Worker shutdown may wait for the profile lifecycle lock. This must
            // run after ExecuteAsync released it, and after the durable commit.
            // The runtime evaluates all profiles, preserving other profiles' sync.
            await _syncRuntime.RefreshSyncEnabledAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            throw new MutationPartiallyCommittedException(
                "Profile history was recovered, but synchronization runtime reconciliation did not complete.",
                innerException: ex);
        }
    }


    private async Task<Guid> ApplyHistoryResetAsync(Guid token, User user, SelfDiagnosticsRecoveryPlan plan, bool confirmed, CancellationToken ct)
    {
        var archive = plan.Archive;
        Guid journalId;
        await using var transaction = await _uow.BeginTransactionAsync(ct);
        try
        {
            await _membershipVerifier.VerifyLocalInstallationAsync(user.UId, user.KeyEpoch, user.MembershipEpoch, ct);
            var currentPlan = await AnalyzeRecoveryAsync(token, user, ct);
            if (!currentPlan.CanRecover || !Hashing.Verify(Convert.FromHexString(plan.PlanId), Convert.FromHexString(currentPlan.PlanId)))
                throw new UnauthorizedAccessException("The account no longer has sufficient recovery authority.");
            // The recovery record and history reset share this transaction. If either fails,
            // both roll back; the original profile remains the recovery source.
            journalId = await StageRecoveryJournalAsync(archive, checked(plan.MaximumKeyEpoch + 1), confirmed, ct);
            if (_revocationDelivery is not null)
                await _revocationDelivery.StageHistoryResetAsync(user.UId, ct);
            // All affected rows belong to this profile. Other profiles and global devices are untouched.
            _cutoffs.DeleteRange(archive.Cutoffs);
            _operations.DeleteRange(archive.Operations);
            _authorizations.DeleteRange(archive.Authorizations);
            _knowledge.DeleteRange(archive.Knowledge);
            await _uow.FlushWritesAsync(ct); // Release exact-installation unique keys before creating the new genesis.
            foreach (var snapshot in archive.Snapshots.Where(snapshot => snapshot.Status is not (UserSyncSnapshotStatus.IsolatedFork or UserSyncSnapshotStatus.RetiredForkEvidence)))
            {
                snapshot.Status = UserSyncSnapshotStatus.SupersededBadEvidence;
                snapshot.QuarantineReason = "profile-device-history-recovery";
                _snapshots.Update(snapshot);
            }
            foreach (var commit in archive.EnrollmentCommits)
            {
                commit.Status = DeviceEnrollmentCommitStatus.Revoked;
                commit.LastError = "profile-device-history-recovery";
                commit.Version = commit.Version < 0 || commit.Version == long.MaxValue ? 1 : commit.Version + 1;
                _enrollmentCommits.Update(commit);
            }
            var now = DateTimeOffset.UtcNow;
            foreach (var source in archive.DeviceLinks.Where(link => link.DeviceId != _identity.LocalDeviceId))
            {
                var link = await _userDevices.GetAsync(user.UId, source.DeviceId, ct);
                if (link is null) continue;
                link.IsDeleted = true; link.DeletedAt = now; link.IsSyncOn = false; link.LastModifiedAt = now;
                _userDevices.Update(link);
            }
            var local = await _localLinks.GetAsync(user.UId, ct);
            var newLocal = local is null;
            local ??= new LocalUserDevice { UserId = user.UId };
            local.LocalDeviceIdentityId = _identity.LocalDeviceId;
            local.IsSyncOn = !confirmed && archive.LocalSyncOn;
            local.GenerateIntegrityHash();
            if (newLocal) await _localLinks.AddAsync(local, ct);
            else _localLinks.Update(local);

            user.KeyEpoch = checked(plan.MaximumKeyEpoch + 1);
            user.MembershipEpoch = 1;
            user.GenerateIntegrityHash();
            _userRepository.Update(user);
            await _authorizations.AddAsync(new UserMembershipAuthorization
            {
                AuthorizationId = Guid.NewGuid(), UserId = user.UId,
                DeviceId = _identity.LocalDeviceId, OriginInstanceId = _identity.OriginInstanceId,
                SignPublicKey = _identity.SignPublicKey.ToArray(), SignPublicKeyHash = Hashing.SHA256Hash(_identity.SignPublicKey),
                AgreementPublicKeyHash = Hashing.SHA256Hash(_identity.AgreementPublicKey),
                TlsCertFingerprint = SyncIdentityUtil.NormalizeFingerprint(_identity.FingerprintHex), DeviceType = _identity.DeviceType,
                StartedMembershipEpoch = 1, MinimumKeyEpoch = user.KeyEpoch, IsActive = true, IsGenesis = true, CreatedAtUtc = now
            }, ct);
            var state = archive.ControlState;
            var newState = state is null;
            state ??= new UserControlState { UserId = user.UId };
            state.LocalOriginInstanceId = _identity.OriginInstanceId;
            state.NextOriginSequence = Math.Max(Math.Max(1, plan.HighestLocalSequence + 1),
                state.NextOriginSequence > 0 && state.NextOriginSequence < long.MaxValue - 1 ? state.NextOriginSequence : 1);
            state.AppliedKeyEpoch = user.KeyEpoch; state.AppliedMembershipEpoch = 1;
            state.HasConflict = false; state.ConflictReason = null;
            state.ConflictingOperationId = null; state.ConflictingOperationHash = null; state.LastUpdatedAtUtc = now;
            if (newState) await _states.AddAsync(state, ct); else _states.Update(state);
            if (archive.SyncState is { } syncState)
            {
                syncState.LastPublishedContentHash = [];
                // Revisions are scoped by key epoch. Unusable old counters can restart
                // inside the fresh epoch; the original evidence remains in the archive.
                syncState.LocalOriginInstanceId = _identity.OriginInstanceId;
                syncState.NextOriginRevision = syncState.NextOriginRevision > 0 && syncState.NextOriginRevision < long.MaxValue - 1
                    ? syncState.NextOriginRevision : 1;
                syncState.LastUpdatedAtUtc = now;
                _syncStates.Update(syncState);
            }
            foreach (var fault in archive.Faults.Where(fault => fault.Scope != UserSyncFaultScope.Database && !UserSyncFaultPolicy.IsTerminal(fault)))
            {
                fault.Status = UserSyncHealthStatus.Superseded;
                fault.RecoveredAtUtc = now;
                fault.NextRecoveryAttemptAtUtc = null; fault.BlocksPublishing = false; fault.BlocksMerge = false;
                fault.BlocksLogin = false; fault.BlocksGarbageCollection = false; fault.BlocksLifecycle = false;
                _faults.Update(fault);
            }
            if (confirmed && archive.Checkpoint is { } oldCheckpoint &&
                (oldCheckpoint.CheckpointSequence <= 0 || oldCheckpoint.CheckpointSequence >= long.MaxValue - 1))
            {
                await _canonicalHealth.DeleteCheckpointAsync(user.UId, ct);
                await _uow.FlushWritesAsync(ct);
            }
            await _canonicalHealth.UpdateCheckpointAsync(user, ct);
            await _loginIdentities.SetCanonicalAsync(user, user.GetGeneralUserDataVersion(), ct);
            await _uow.FlushWritesAsync(ct);
            await transaction.CommitAsync(ct);
            _historyResetCommitted = true;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            _uow.DiscardPendingWrites();
            throw;
        }
        BackendDebugLog.Warning($"Recovered device history. UserId={user.UId}, Confirmed={confirmed}, JournalId={archive.JournalId}, NewKeyEpoch={user.KeyEpoch}.", category: "SelfDiagnostics");
        return journalId;
    }
}
