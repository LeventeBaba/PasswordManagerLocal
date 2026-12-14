using System.Text.Json;
using PasswordManagerLocal.Common.Backend.Constants;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Utils;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Internal.Revocation;
using PasswordManagerLocal.Common.Backend.Sync.ControlOperations;

namespace PasswordManagerLocal.Common.Backend.Services.Synchronization;

/// <summary>Derives delivery obligations from the original signed historical declaration, never current links or transport ACKs.</summary>
public sealed class RevocationDeliveryService(IRevocationReceiptRepository evidence, IUserControlOperationRepository operations,
    IUserControlStateRepository states, IDeletedUserBarrierRepository barriers,
    IUserMembershipAuthorizationRepository membership, ICriticalControlIngressStore? ingress = null) : IRevocationDeliveryService
{
    public async Task<bool> HasPendingDeliveryAsync(CancellationToken ct = default) =>
        ingress?.HasPendingOrUncertain == true || (await GetSnapshotsAsync(ct)).Any(s => s.RequiresNetworking);


    public async Task<IReadOnlyList<Guid>> ListPendingUserIdsAsync(CancellationToken ct = default) =>
        (await GetSnapshotsAsync(ct)).Where(s => s.RequiresNetworking).Select(s => s.UserId)
            .Concat(ingress?.SuspendedUserIds ?? []).Distinct().Order().ToArray();


    public async Task<bool> HasPendingForPeerAsync(Guid deviceId, CancellationToken ct = default)
    {
        var pending = (await ListPendingUserIdsAsync(ct)).ToHashSet();
        return (await membership.ListUserIdsForDeviceAsync(deviceId, ct)).Any(pending.Contains);
    }


    public async Task StageHistoryResetAsync(Guid userId, CancellationToken ct = default)
    {
        var snapshots = (await GetSnapshotsAsync(ct)).ToDictionary(s => s.OperationId);
        foreach (var context in (await evidence.ListEvidenceAsync(ct)).Where(e => e.UserId == userId))
        {
            if (snapshots.TryGetValue(context.OperationId, out var state) && state.State == RevocationDeliveryState.Completed) continue;
            if (context.HistoryResetBlocked) continue;
            context.HistoryResetBlocked = true;
            evidence.UpdateEvidence(context);
        }
    }


    public async Task<IReadOnlyList<RevocationDeliverySnapshot>> GetSnapshotsAsync(CancellationToken ct = default)
    {
        var stored = await evidence.ListEvidenceAsync(ct);
        var live = (await operations.ListAllRelayableAsync(ct)).Where(o =>
            o.OperationType is UserControlOperationType.DeviceRemoval or UserControlOperationType.AccountDeletion).ToArray();
        var result = new Dictionary<Guid, RevocationDeliverySnapshot>();
        var contexts = new Dictionary<Guid, RevocationDeliveryContext>();
        var conflicts = new Dictionary<Guid, bool>();
        foreach (var context in stored)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (!conflicts.TryGetValue(context.UserId, out var conflicted))
                {
                    conflicted = (await states.GetAsync(context.UserId, ct))?.HasConflict == true ||
                        (await barriers.GetAsync(context.UserId, ct))?.HasConflict == true;
                    conflicts[context.UserId] = conflicted;
                }
                var row = await operations.GetByIdAsync(context.OperationId, ct);
                if (context.HistoryResetBlocked && row is null && !conflicted && !context.HasReceiptConflict)
                {
                    // The receipt protocol cannot advertise/request this absent live operation
                    // in the replacement history. Validate the complete frozen chain before
                    // treating it as dormant, retaining every obligation and permanent barrier.
                    var frozen = RevocationReceiptRules.ReadEvidence(context);
                    _ = RevocationDeliveryHistoryUtil.Validate(context, frozen.Operation, frozen.Members);
                    var retainedReceipts = await evidence.ListAsync(context.OperationId, ct);
                    foreach (var receipt in retainedReceipts)
                    {
                        var signed = RevocationReceiptRules.VerifyStored(receipt, frozen.Operation, frozen.Members);
                        if (signed.Kind == RevocationReceiptKind.AppliedReceiptStored)
                            RevocationReceiptRules.ValidateCustody(signed, frozen.Operation, retainedReceipts);
                    }
                    result[context.OperationId] = Blocked(context.OperationId, context.UserId,
                        "Verified historical evidence has no live operation in the replacement history.",
                        RevocationDeliveryWorkKind.DormantHistoryResetEvidence);
                    continue;
                }
                if (conflicted || context.HasReceiptConflict)
                {
                    result[context.OperationId] = Blocked(context.OperationId, context.UserId,
                        "Unresolved authority or authenticated receipt conflict.", RevocationDeliveryWorkKind.AuthorityConflict);
                    continue;
                }
                if (context.HistoryResetBlocked)
                {
                    result[context.OperationId] = Blocked(context.OperationId, context.UserId,
                        "Reset-blocked evidence still has live authority requiring conservative reconciliation.",
                        RevocationDeliveryWorkKind.BlockedHistoryResetEvidence);
                    continue;
                }
                if (
                    row is { Status: not UserControlOperationStatus.Applied })
                    throw new InvalidDataException("The revocation has unresolved authority, receipt or reset evidence.");
                var verified = RevocationReceiptRules.ReadEvidence(context);
                var required = RevocationDeliveryHistoryUtil.Validate(context, verified.Operation, verified.Members);
                if (row is not null && (row.UserId != context.UserId || !Hashing.Verify(row.OperationHash, context.OperationHash) ||
                    row.OperationType != verified.Operation.OperationType || row.OriginDeviceId != verified.Operation.OriginDeviceId ||
                    row.OriginInstanceId != verified.Operation.OriginInstanceId || row.OriginSequence != verified.Operation.OriginSequence ||
                    row.PreviousMembershipEpoch != verified.Operation.PreviousMembershipEpoch || row.ResultingMembershipEpoch != verified.Operation.ResultingMembershipEpoch ||
                    row.PreviousKeyEpoch != verified.Operation.PreviousKeyEpoch || row.ResultingKeyEpoch != verified.Operation.ResultingKeyEpoch ||
                    row.ConflictingOperationHash is not null))
                    throw new InvalidDataException("The live revocation conflicts with its frozen identity.");
                var receipts = await evidence.ListAsync(context.OperationId, ct);
                foreach (var receipt in receipts)
                {
                    var signed = RevocationReceiptRules.VerifyStored(receipt, verified.Operation, verified.Members);
                    if (signed.Kind == RevocationReceiptKind.AppliedReceiptStored)
                        RevocationReceiptRules.ValidateCustody(signed, verified.Operation, receipts);
                }
                contexts.Add(context.OperationId, new(verified.Operation, required, receipts, await evidence.ListDebtsAsync(context.OperationId, ct)));
            }
            catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException or
                UnauthorizedAccessException or InvalidOperationException or ArgumentException or System.Security.Cryptography.CryptographicException or PasswordManagerLocal.Common.Backend.Exceptions.SyncStateUnavailableException)
            {
                result[context.OperationId] = Blocked(context.OperationId, context.UserId, "Unresolved revocation delivery evidence.");
            }
        }
        foreach (var operation in live)
        {
            if (contexts.ContainsKey(operation.OperationId) || result.ContainsKey(operation.OperationId))
                continue;

            if (operation.Status == UserControlOperationStatus.Applied && IsLegacyRevocation(operation))
            {
                result[operation.OperationId] = Blocked(operation.OperationId, operation.UserId,
                    "The historical revocation remains relayable. Delivery cannot be proven by current receipts.",
                    RevocationDeliveryWorkKind.LegacyDeliveryUnverified);
                continue;
            }

            result[operation.OperationId] = Blocked(operation.OperationId, operation.UserId,
                "The revocation is pending application or lacks authenticated recipient evidence.");
        }

        // All retirement dependencies advance membership, or end in account deletion. Evaluate
        // successors first, avoiding recursive completion or arrival-order dependence.
        foreach (var context in contexts.Values.OrderByDescending(c => c.Operation.PreviousMembershipEpoch)
                     .ThenByDescending(c => c.Operation.PreviousKeyEpoch).ThenBy(c => c.Operation.OperationId))
        {
            var operation = context.Operation;
            var retired = context.Required.Where(member => contexts.Values.Any(successor =>
                result.TryGetValue(successor.Operation.OperationId, out var successorState) &&
                successorState.State == RevocationDeliveryState.Completed && SafelyRetires(successor, context, member))).ToArray();
            var remaining = context.Required.Except(retired).ToArray();
            var applied = remaining.Select(member => context.Receipts.SingleOrDefault(r =>
                r.Kind == RevocationReceiptKind.Applied && r.RecipientAuthorizationId == member.AuthorizationId &&
                r.RecipientDeviceId == member.DeviceId && r.RecipientOriginInstanceId == member.OriginInstanceId)).ToArray();
            var appliedCount = applied.Count(r => r is not null);
            var custodyMissing = remaining.Length > 1 && applied.Where(r => r is not null).Any(receipt =>
                !context.Receipts.Any(custody => custody.Kind == RevocationReceiptKind.AppliedReceiptStored &&
                    custody.RecipientAuthorizationId != receipt!.RecipientAuthorizationId &&
                    remaining.Any(m => m.AuthorizationId == custody.RecipientAuthorizationId) &&
                    Hashing.Verify(custody.AttestedReceiptHash, receipt.ReceiptHash)));
            var evidenceDebt = context.Debts.Any(d => remaining.Any(m => m.AuthorizationId == d.PeerAuthorizationId &&
                m.DeviceId == d.PeerDeviceId && m.OriginInstanceId == d.PeerOriginInstanceId));
            var complete = appliedCount + retired.Length == context.Required.Length && !custodyMissing && !evidenceDebt;
            result[operation.OperationId] = new(operation.OperationId, operation.UserId,
                complete ? RevocationDeliveryState.Completed : appliedCount + retired.Length > 0
                    ? RevocationDeliveryState.PartiallyDelivered : RevocationDeliveryState.Pending,
                context.Required.Length, appliedCount, retired.Length, custodyMissing || evidenceDebt,
                complete ? null : evidenceDebt ? "A required peer's committed evidence inventory is still incomplete." : custodyMissing ? "Signed custody evidence remains outstanding." : "Required installations have not applied the revocation.",
                complete ? RevocationDeliveryWorkKind.Completed : custodyMissing || evidenceDebt
                    ? RevocationDeliveryWorkKind.PendingEvidenceCustody : RevocationDeliveryWorkKind.AwaitingRecipientEvidence);
        }
        return result.Values.OrderBy(s => s.UserId).ThenBy(s => s.OperationId).ToArray();
    }


    private bool IsLegacyRevocation(UserControlOperation row)
    {
        try
        {
            var envelope = UserControlOperationEnvelopeUtil.Deserialize(row.EnvelopePayload);
            return UserControlOperationEnvelopeUtil.IsLegacy(envelope) &&
                envelope.OperationId == row.OperationId && envelope.UserId == row.UserId &&
                envelope.OperationType == row.OperationType && Hashing.Verify(envelope.OperationHash, row.OperationHash);
        }
        catch (Exception exception) when (exception is InvalidDataException or JsonException or ArgumentException or OverflowException)
        {
            return false;
        }
    }


    private bool SafelyRetires(RevocationDeliveryContext successor, RevocationDeliveryContext original, UserMembershipAuthorization member)
    {
        var later = successor.Operation;
        if (later.UserId != original.Operation.UserId || later.PreviousMembershipEpoch < original.Operation.ResultingMembershipEpoch ||
            later.PreviousKeyEpoch < original.Operation.PreviousKeyEpoch || later.OperationId == original.Operation.OperationId) return false;
        if (!later.RevocationMembers.Any(m => m.AuthorizationId == member.AuthorizationId && m.DeviceId == member.DeviceId &&
                m.OriginInstanceId == member.OriginInstanceId && Hashing.Verify(m.SignPublicKeyHash, member.SignPublicKeyHash))) return false;
        if (later.OperationType == UserControlOperationType.AccountDeletion) return true;
        if (later.OperationType != UserControlOperationType.DeviceRemoval) return false;
        var removal = UserControlOperationEnvelopeUtil.DeserializeDeviceRemovalPayload(later.OperationPayload);
        return removal.RemovedDeviceId == member.DeviceId && removal.Origins.Any(o => o.AuthorizationId == member.AuthorizationId &&
            o.OriginInstanceId == member.OriginInstanceId && Hashing.Verify(o.SignPublicKeyHash, member.SignPublicKeyHash));
    }


    private RevocationDeliverySnapshot Blocked(Guid operation, Guid user, string reason,
        RevocationDeliveryWorkKind kind = RevocationDeliveryWorkKind.UnverifiedEvidence) =>
        new(operation, user, RevocationDeliveryState.Blocked, 0, 0, 0, false, reason, kind);
}
