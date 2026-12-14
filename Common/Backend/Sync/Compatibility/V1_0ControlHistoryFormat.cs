using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Sync.ControlOperations;

namespace PasswordManagerLocal.Common.Backend.Sync.Compatibility;

/// <summary>Canonical bytes used by production v1.0. Retain for immutable signed history.</summary>
internal static class V1_0ControlHistoryFormat
{
    private const string ContentDomain = "PasswordManagerLocal.Common.Backend.UserControlOperation.Content.v2";
    private const string SignatureDomain = "PasswordManagerLocal.Common.Backend.UserControlOperation.Signature.v2";

    internal static void ValidateEnvelope(UserControlOperationEnvelope envelope)
    {
        if (envelope.RevocationMembers.Count != 0 || envelope.RevocationHistoryProofs.Count != 0)
            throw new InvalidDataException("Legacy control operations cannot carry current revocation declarations or proofs.");

        if (envelope.OperationType == UserControlOperationType.DeviceRemoval &&
            UserControlOperationEnvelopeUtil.DeserializeDeviceRemovalPayload(envelope.OperationPayload).ForkExclusion is not null)
            throw new InvalidDataException("Legacy device removals cannot carry fork-exclusion proof.");

        if (envelope.OperationType == UserControlOperationType.AccountDeletion)
            _ = UserControlOperationEnvelopeUtil.DeserializeAccountDeletionPayload(envelope);
    }


    internal static byte[] CalculateOperationHash(UserControlOperationEnvelope envelope)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(ContentDomain);
        writer.Write(envelope.OperationId.ToByteArray());
        writer.Write(envelope.UserId.ToByteArray());
        writer.Write((byte)envelope.OperationType);
        writer.Write(envelope.OriginDeviceId.ToByteArray());
        writer.Write(envelope.OriginInstanceId.ToByteArray());
        writer.Write(envelope.OriginSequence);
        writer.Write(envelope.PreviousKeyEpoch);
        writer.Write(envelope.ResultingKeyEpoch);
        writer.Write(envelope.PreviousMembershipEpoch);
        writer.Write(envelope.ResultingMembershipEpoch);
        writer.Write(envelope.CreatedAtUtc.ToUniversalTime().ToUnixTimeMilliseconds());
        SyncCryptoUtil.WriteBytes(writer, envelope.PayloadHash);
        SyncCryptoUtil.WriteBytes(writer, envelope.OriginSignPublicKey);
        return Hashing.SHA256Hash(stream.ToArray());
    }


    internal static byte[] BuildSignatureBytes(UserControlOperationEnvelope envelope)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(SignatureDomain);
        writer.Write(envelope.OperationId.ToByteArray());
        writer.Write(envelope.UserId.ToByteArray());
        writer.Write(envelope.OriginDeviceId.ToByteArray());
        writer.Write(envelope.OriginInstanceId.ToByteArray());
        writer.Write(envelope.OriginSequence);
        SyncCryptoUtil.WriteBytes(writer, envelope.OperationHash);
        return stream.ToArray();
    }


    internal static byte[] CalculateAccountDeletionMembershipHistoryHash(IEnumerable<AccountDeletionKnownMember> members)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("PasswordManagerLocal.Common.Backend.AccountDeletionMembershipHistory.v1");
        var ordered = members.OrderBy(member => member.AuthorizationId).ToArray();
        writer.Write(ordered.Length);
        foreach (var member in ordered)
        {
            writer.Write(member.AuthorizationId.ToByteArray());
            writer.Write(member.DeviceId.ToByteArray());
            writer.Write(member.OriginInstanceId.ToByteArray());
            writer.Write(member.StartedMembershipEpoch);
            writer.Write(member.EndedMembershipEpoch.HasValue);
            if (member.EndedMembershipEpoch.HasValue) writer.Write(member.EndedMembershipEpoch.Value);
            writer.Write(member.MinimumKeyEpoch);
            writer.Write(member.MaximumKeyEpoch.HasValue);
            if (member.MaximumKeyEpoch.HasValue) writer.Write(member.MaximumKeyEpoch.Value);
            SyncCryptoUtil.WriteBytes(writer, member.SignPublicKeyHash);
            writer.Write(member.AdditionOperationId.HasValue);
            if (member.AdditionOperationId.HasValue) writer.Write(member.AdditionOperationId.Value.ToByteArray());
            writer.Write(member.RemovalOperationId.HasValue);
            if (member.RemovalOperationId.HasValue) writer.Write(member.RemovalOperationId.Value.ToByteArray());
        }
        return Hashing.SHA256Hash(stream.ToArray());
    }


    internal static byte[] CalculateAccountDeletionPayloadIntegrityHash(AccountDeletionPayload payload)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("PasswordManagerLocal.Common.Backend.AccountDeletionPayload.v1");
        writer.Write(payload.UserId.ToByteArray());
        writer.Write(payload.DeletionGeneration.ToByteArray());
        writer.Write(payload.KeyEpoch);
        writer.Write(payload.MembershipEpoch);
        SyncCryptoUtil.WriteBytes(writer, payload.MembershipHistoryHash);
        return Hashing.SHA256Hash(stream.ToArray());
    }
}
