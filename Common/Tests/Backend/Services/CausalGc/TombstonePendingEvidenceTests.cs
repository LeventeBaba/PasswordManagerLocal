using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Models.Encrypted;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Vault;
using PasswordManagerLocal.Common.Backend.Sync.Snapshots;
using static PasswordManagerLocal.Common.Tests.TestInfrastructure.CausalCollectionTestSupport;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Backend.Services.CausalGc;

[TestClass]
public sealed class TombstonePendingEvidenceTests
{
    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("CausalGC")]
    [DataRow("stored-only")]
    [DataRow("missing-anchor")]
    [DataRow("hash-mismatch")]
    [DataRow("bad-signature")]
    [DataRow("recovery-candidate")]
    [DataRow("isolated-corrupt")]
    [DataRow("terminal-fork")]
    [DataRow("control-conflict")]
    public async Task CollectAsync_UnresolvedOrUnverifiablePendingEvidence_RetainsBothDeletions(string blocker)
    {
        using var scenario = await PendingCausalScenario.CreateAsync();
        var services = scenario.Host.Services;
        var snapshots = services.GetRequiredService<IUserSyncSnapshotRepository>();
        switch (blocker)
        {
            case "stored-only": scenario.PendingKnowledge.HighestMergedRevision = 0; break;
            case "missing-anchor": snapshots.Delete(scenario.LaterAnchorRow); break;
            case "hash-mismatch": scenario.PendingKnowledge.HighestStoredSnapshotHash[0] ^= 1; break;
            case "bad-signature": scenario.PendingRow.OriginSignature[0] ^= 1; break;
            case "recovery-candidate": scenario.PendingRow.Status = UserSyncSnapshotStatus.RecoveryCandidate; break;
            case "isolated-corrupt": scenario.PendingRow.Status = UserSyncSnapshotStatus.IsolatedCorrupt; break;
            case "terminal-fork": scenario.PendingRow.Status = UserSyncSnapshotStatus.IsolatedFork; break;
            case "control-conflict":
                await services.GetRequiredService<IUserControlStateRepository>().AddAsync(new UserControlState
                {
                    UserId = scenario.UserId, HasConflict = true, AppliedKeyEpoch = 2, AppliedMembershipEpoch = 2
                });
                break;
        }
        var result = await CreateCollector(services, CreateRealPublisher(services)).CollectAsync(scenario.UserId, scenario.Key);
        Assert.IsFalse(result.Changed);
        Assert.AreEqual(0, result.RemovedCount);
        var user = (await services.GetRequiredService<IUserRepository>().GetByIdWithRelationsAsync(scenario.UserId))!;
        using var data = await services.GetRequiredService<IUserDataReaderService>().GetAndVerifyUserDataBundleAsync(user, scenario.Key);
        Assert.AreEqual(2, data.UserPasswordsData.DeletedPasswords.Count);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("CausalGC")]
    public async Task PendingEvidenceRules_ArrivalOrderDoesNotChangeTheBlockingOrigin()
    {
        using var scenario = await PendingCausalScenario.CreateAsync();
        var pending = UserSnapshotEvidenceUtil.DeserializeExact(scenario.PendingRow);
        var later = UserSnapshotEvidenceUtil.DeserializeExact(scenario.LaterAnchorRow);
        var reference = new TombstoneCausalReference
        {
            OriginDeviceId = later.OriginDeviceId, OriginInstanceId = later.OriginInstanceId,
            UserKeyEpoch = later.UserKeyEpoch, MembershipEpoch = later.MembershipEpoch, OriginRevision = later.OriginRevision
        };
        var second = UserSnapshotEvidenceUtil.DeserializeExact(scenario.PendingRow);
        second.UserKeyEpoch = 2;
        second.OriginRevision = 3; // A different key namespace has no merged proof.
        scenario.SignPending(second);
        await scenario.Host.Services.GetRequiredService<IUserMembershipAuthorizationService>().VerifySnapshotAuthorAsync(second);
        var knowledge = new Dictionary<(Guid, Guid, long), UserRevisionKnowledge>
        {
            [(pending.OriginDeviceId, pending.OriginInstanceId, pending.UserKeyEpoch)] = scenario.PendingKnowledge
        };
        var receipts = new Dictionary<(Guid, Guid), List<UserSnapshotEnvelope>>
        {
            [(later.OriginDeviceId, later.OriginInstanceId)] = [later]
        };
        Assert.AreEqual(TombstonePendingEvidenceRules.Evaluate(reference, [pending, second], knowledge, receipts),
            TombstonePendingEvidenceRules.Evaluate(reference, [second, pending], knowledge, receipts));
    }
}
