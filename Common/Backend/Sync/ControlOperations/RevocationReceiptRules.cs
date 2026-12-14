using System.Text.Json;
using Google.Protobuf;
using PasswordManagerLocal.Common.Backend.Constants;
using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Utils;
using PasswordManagerLocal.Common.Backend.Internal.Serialization;

namespace PasswordManagerLocal.Common.Backend.Sync.ControlOperations;

internal static class RevocationReceiptRules
{
    internal static bool IsRequired(UserControlOperationEnvelope operation, Guid authorizationId) =>
        RevocationDeliveryHistoryUtil.IsRequired(operation, authorizationId);


    internal static void ValidateCustody(RevocationDeliveryReceipt custody, UserControlOperationEnvelope operation,
        IReadOnlyList<StoredRevocationReceipt> rows)
    {
        var applied = rows.SingleOrDefault(r => r.Kind == RevocationReceiptKind.Applied && Hashing.Verify(r.ReceiptHash, custody.AttestedReceiptHash));
        if (applied is null) throw new SyncStateUnavailableException("Receive the exact signed application receipt before its custody proof.");
        if (applied.RecipientAuthorizationId == custody.RecipientAuthorizationId ||
            !IsRequired(operation, custody.RecipientAuthorizationId) || !IsRequired(operation, applied.RecipientAuthorizationId))
            throw new InvalidDataException("Custody must be attested by a distinct required historical installation.");
    }


    internal static (UserControlOperationEnvelope Operation, UserMembershipAuthorization[] Members) ReadEvidence(RevocationReceiptEvidence evidence)
    {
        var operation = UserControlOperationEnvelopeUtil.Deserialize(evidence.EnvelopePayload);
        if (operation.OperationId != evidence.OperationId || operation.UserId != evidence.UserId ||
            !Hashing.Verify(operation.OperationHash, evidence.OperationHash))
            throw new InvalidDataException("The frozen revocation evidence is inconsistent.");
        var members = JsonSerializer.Deserialize(evidence.AuthorizationPayload,
            BackendJsonSerializerContext.Default.RevocationReceiptAuthorizations)
            ?? throw new InvalidDataException("The frozen revocation signing history is missing.");
        if (members.Length == 0 || members.Length > SyncConstants.MaxUserControlInventoryEntries ||
            members.Select(m => m.AuthorizationId).Distinct().Count() != members.Length ||
            members.Select(m => (m.DeviceId, m.OriginInstanceId)).Distinct().Count() != members.Length)
            throw new InvalidDataException("The frozen revocation signing history is invalid.");
        var author = members.SingleOrDefault(m => m.DeviceId == operation.OriginDeviceId && m.OriginInstanceId == operation.OriginInstanceId)
            ?? throw new InvalidDataException("The original revocation signing identity is missing.");
        UserControlOperationEnvelopeUtil.VerifyWithSigningKey(operation, author.SignPublicKey);
        return (operation, members);
    }


    internal static RevocationDeliveryReceipt VerifyStored(StoredRevocationReceipt stored, UserControlOperationEnvelope operation,
        UserMembershipAuthorization[] members)
    {
        var receipt = RevocationDeliveryReceiptUtil.Deserialize(stored.Payload);
        var member = members.SingleOrDefault(m => m.AuthorizationId == receipt.RecipientAuthorizationId)
            ?? throw new InvalidDataException("The stored receipt signer is unknown.");
        RevocationDeliveryReceiptUtil.Verify(receipt, operation, member);
        if (stored.OperationId != receipt.OperationId || stored.UserId != receipt.UserId ||
            stored.RecipientDeviceId != receipt.RecipientDeviceId || stored.RecipientOriginInstanceId != receipt.RecipientOriginInstanceId ||
            stored.RecipientAuthorizationId != receipt.RecipientAuthorizationId || stored.Kind != receipt.Kind ||
            !Hashing.Verify(stored.AttestedReceiptHash, receipt.AttestedReceiptHash) ||
            !Hashing.Verify(stored.ReceiptHash, RevocationDeliveryReceiptUtil.Hash(receipt)))
            throw new InvalidDataException("The stored receipt identity or hash is inconsistent.");
        return receipt;
    }


    public static RevocationReceiptInventoryEntry ToInventory(RevocationDeliveryReceipt r) => new()
    {
        OperationId = r.OperationId.ToString("N"), RecipientDeviceId = r.RecipientDeviceId.ToString("N"),
        RecipientOriginInstanceId = r.RecipientOriginInstanceId.ToString("N"), RecipientAuthorizationId = r.RecipientAuthorizationId.ToString("N"),
        Kind = (int)r.Kind, AttestedReceiptHash = ByteString.CopyFrom(r.AttestedReceiptHash), ReceiptHash = ByteString.CopyFrom(RevocationDeliveryReceiptUtil.Hash(r))
    };


    public static (Guid, Guid, Guid, Guid, int, string) Key(RevocationReceiptInventoryEntry e)
    {
        if (!Guid.TryParse(e.OperationId, out var operation) || operation == Guid.Empty ||
            !Guid.TryParse(e.RecipientDeviceId, out var device) || device == Guid.Empty ||
            !Guid.TryParse(e.RecipientOriginInstanceId, out var instance) || instance == Guid.Empty ||
            !Guid.TryParse(e.RecipientAuthorizationId, out var authorization) || authorization == Guid.Empty ||
            !Enum.IsDefined((RevocationReceiptKind)e.Kind) || e.Kind is < 1 or > 3 ||
            (e.Kind == 3 ? e.AttestedReceiptHash.Length != 32 : e.AttestedReceiptHash.Length != 0) ||
            e.ReceiptHash.Length != SyncConstants.SyncDeltaPayloadHashBytes)
            throw new InvalidDataException("The revocation receipt inventory identity is invalid.");
        return (operation, device, instance, authorization, e.Kind, Convert.ToHexString(e.AttestedReceiptHash.Span));
    }


    public static IReadOnlyList<RevocationReceiptInventoryEntry> FindMissingReceipts(
        IEnumerable<UserControlOperationUserInventory> localUsers, IEnumerable<UserControlOperationUserInventory> remoteUsers)
    {
        var local = localUsers.ToArray();
        var operations = local.SelectMany(u => u.Operations.Select(o => (Id: Guid.Parse(o.OperationId), User: Guid.Parse(u.UserId))))
            .ToDictionary(o => o.Id, o => o.User);
        var known = local.SelectMany(u => u.Receipts).ToDictionary(RevocationReceiptRules.Key);
        var seen = new HashSet<(Guid, Guid, Guid, Guid, int, string)>();
        var result = new List<RevocationReceiptInventoryEntry>();
        var total = 0;
        foreach (var user in remoteUsers)
        {
            if (!Guid.TryParse(user.UserId, out var userId) || userId == Guid.Empty)
                throw new InvalidDataException("The receipt inventory user identity is invalid.");
            foreach (var receipt in user.Receipts.OrderBy(r => r.Kind == 3))
            {
                if (++total > SyncConstants.MaxRevocationReceiptInventoryEntries)
                    throw new InvalidDataException("The remote receipt inventory is too large.");
                var key = RevocationReceiptRules.Key(receipt);
                if (!seen.Add(key)) throw new InvalidDataException("Duplicate receipt inventory identity.");
                // Receive/apply the revocation first. A receipt never substitutes for the operation.
                if (!operations.TryGetValue(key.Item1, out var operationUser)) continue;
                if (operationUser != userId) throw new InvalidDataException("Cross-user receipt inventory replay.");
                if (known.TryGetValue(key, out var existing))
                {
                    if (!Hashing.Verify(existing.ReceiptHash.Span, receipt.ReceiptHash.Span))
                        throw new InvalidDataException("Conflicting revocation receipt hash.");
                    continue;
                }
                if (receipt.Kind == 3 && !local.SelectMany(u => u.Receipts).Concat(result).Any(r =>
                        r.Kind == (int)RevocationReceiptKind.Applied && Hashing.Verify(r.ReceiptHash.Span, receipt.AttestedReceiptHash.Span)))
                    continue;
                if (result.Count < SyncConstants.MaxRevocationReceiptsPerCall) result.Add(receipt.Clone());
            }
        }
        return result;
    }
}
