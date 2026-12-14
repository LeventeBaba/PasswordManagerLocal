using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Sync.ControlOperations;

namespace PasswordManagerLocal.Common.Tests.Backend.Sync.Compatibility;

[TestClass]
public sealed class V1_0SignedControlHistoryTests
{
    // Fixed Ed25519 fixture derived independently from v1.0 canonical bytes and JSON.
    private const string LegacyDeletion = """
        {
          "OperationId": "11223344-5566-7788-9900-000000000001",
          "UserId": "11223344-5566-7788-9900-000000000002",
          "OperationType": 5,
          "OriginDeviceId": "11223344-5566-7788-9900-000000000003",
          "OriginInstanceId": "11223344-5566-7788-9900-000000000004",
          "OriginSequence": 1,
          "PreviousKeyEpoch": 1,
          "ResultingKeyEpoch": 1,
          "PreviousMembershipEpoch": 1,
          "ResultingMembershipEpoch": 1,
          "CreatedAtUtc": "2026-01-01T00:00:00+00:00",
          "OperationPayload": "eyJVc2VySWQiOiIxMTIyMzM0NC01NTY2LTc3ODgtOTkwMC0wMDAwMDAwMDAwMDIiLCJEZWxldGlvbkdlbmVyYXRpb24iOiIxMTIyMzM0NC01NTY2LTc3ODgtOTkwMC0wMDAwMDAwMDAwMDUiLCJLZXlFcG9jaCI6MSwiTWVtYmVyc2hpcEVwb2NoIjoxLCJLbm93bk1lbWJlcnMiOlt7IkF1dGhvcml6YXRpb25JZCI6IjExMjIzMzQ0LTU1NjYtNzc4OC05OTAwLTAwMDAwMDAwMDAwNiIsIkRldmljZUlkIjoiMTEyMjMzNDQtNTU2Ni03Nzg4LTk5MDAtMDAwMDAwMDAwMDAzIiwiT3JpZ2luSW5zdGFuY2VJZCI6IjExMjIzMzQ0LTU1NjYtNzc4OC05OTAwLTAwMDAwMDAwMDAwNCIsIlN0YXJ0ZWRNZW1iZXJzaGlwRXBvY2giOjEsIkVuZGVkTWVtYmVyc2hpcEVwb2NoIjpudWxsLCJNaW5pbXVtS2V5RXBvY2giOjEsIk1heGltdW1LZXlFcG9jaCI6bnVsbCwiU2lnblB1YmxpY0tleUhhc2giOiJWa2RhcDFSalIwd0NoZDlkdnl2S3R6Mm1VVFdJT2VtM2RJR3k2ckVIY0l3PSIsIkFkZGl0aW9uT3BlcmF0aW9uSWQiOm51bGwsIlJlbW92YWxPcGVyYXRpb25JZCI6bnVsbH1dLCJNZW1iZXJzaGlwSGlzdG9yeUhhc2giOiJuU05GS3pKb1h0aVRXT1hVQjhxTUMyMmhXWGR5V0poK1hZWGJvL09wcFE4PSIsIkludGVncml0eUhhc2giOiJETXRjZ0JsOXVvTTY5UmplQ1BHY2RkU2ZhM0lWSGNGUlMrckVkUnZQMlhrPSJ9",
          "PayloadHash": "1n9uLdTtQmVOcvoRVTKvqifZpy5eAoTRwJT/aUJRsQU=",
          "OperationHash": "DdiADHcDHWoY3H/IAG1H6cFi7k+VgQ31xU37WDFo+f8=",
          "OriginSignPublicKey": "A6EHv/POEL4dcN0Y50vAmWfk1jCbpQ1fHdyGZBJVMbg=",
          "OriginSignature": "sdEGe6T7H6tcXeX2eh/7sJBTxMUh3BTaZ9hcJ0RThsWO/kpLGh6svLYPGzV8/vMsq3EE9TEVMigCRcotutBVBw=="
        }
        """;

    [TestMethod]
    public void HistoricalDeletion_VerifiesAndRelaysUnderItsOriginalIdentity()
    {
        var envelope = ReadLegacyDeletion();
        Assert.IsNull(envelope.FormatVersion);
        UserControlOperationEnvelopeUtil.VerifyWithSigningKey(envelope, envelope.OriginSignPublicKey);
        var payload = UserControlOperationEnvelopeUtil.DeserializeAccountDeletionPayload(envelope);
        var barrier = DeletedUserBarrierUtil.Create(envelope, payload, envelope.CreatedAtUtc);
        Assert.AreEqual(payload.DeletionGeneration, barrier.DeletionGeneration);

        var relayed = UserControlOperationEnvelopeUtil.Deserialize(
            UserControlOperationEnvelopeUtil.Serialize(UserControlOperationEnvelopeUtil.CopyCoreProof(envelope)));
        UserControlOperationEnvelopeUtil.VerifyWithSigningKey(relayed, envelope.OriginSignPublicKey);
        CollectionAssert.AreEqual(envelope.OperationPayload, relayed.OperationPayload);
        CollectionAssert.AreEqual(envelope.OperationHash, relayed.OperationHash);
        CollectionAssert.AreEqual(envelope.OriginSignature, relayed.OriginSignature);
    }

    [TestMethod]
    public void LegacySignature_CannotBeRelabeledAsCurrent()
    {
        var envelope = ReadLegacyDeletion();
        envelope.FormatVersion = UserControlOperationEnvelopeUtil.CurrentFormatVersion;
        Assert.ThrowsExactly<InvalidDataException>(() =>
            UserControlOperationEnvelopeUtil.VerifyWithSigningKey(envelope, envelope.OriginSignPublicKey));
    }

    [TestMethod]
    public void LegacySignature_CannotAuthorizeAnUnsignedRecipientDeclaration()
    {
        var envelope = ReadLegacyDeletion();
        var payload = UserControlOperationEnvelopeUtil.DeserializeAccountDeletionPayload(envelope);
        var member = payload.KnownMembers.Single();
        member.SignPublicKey = envelope.OriginSignPublicKey;
        envelope.RevocationMembers.Add(member);
        Assert.ThrowsExactly<InvalidDataException>(() =>
            UserControlOperationEnvelopeUtil.VerifyWithSigningKey(envelope, envelope.OriginSignPublicKey));
    }

    private static UserControlOperationEnvelope ReadLegacyDeletion() =>
        UserControlOperationEnvelopeUtil.Deserialize(Encoding.UTF8.GetBytes(LegacyDeletion));
}
