using Google.Protobuf;
using Microsoft.Data.Sqlite;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Constants;
using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Repositories;
using PasswordManagerLocal.Common.Backend.Services;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Sync.ControlOperations;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

[TestClass]
[TestCategory("Backend")]
[TestCategory("Integration")]
[TestCategory("Security")]
public sealed class RevocationReceiptServiceTests
{
    [TestMethod]
    [TestCategory("StorageBudget")]
    public async Task ExhaustedRevocationReserve_PreservesDeletionBarrierAndPendingOperation_WithoutAppliedReceipt()
    {
        await using var scenario = await RevocationReceiptScenario.CreateAsync();
        await using var connection = scenario.Db.Connections.CreateConnection();
        await connection.OpenAsync();
        await PasswordManagerLocal.Common.Tests.TestInfrastructure.Storage.SqliteStorageTestCommands.SetBudgetAsync(connection, "Revocation", 1);
        await Assert.ThrowsExactlyAsync<PasswordManagerLocal.Common.Core.Exceptions.StorageCapacityExceededException>(() =>
            scenario.Inbox.StoreAndApplyAsync(scenario.Operation, scenario.Peers[0].LocalDeviceId));
        await AssertDeletionRemainsPendingAsync(scenario);
        await PasswordManagerLocal.Common.Tests.TestInfrastructure.Storage.SqliteStorageTestCommands.SetBudgetAsync(connection,
            "Revocation", StorageCapacityConstants.RevocationBytes);
        var retry = await scenario.Inbox.TryApplyStoredAsync(scenario.Operation.OperationId);
        Assert.AreEqual(UserControlOperationReceiptState.Applied, retry.State);
        Assert.AreEqual(1, (await scenario.Db.RevocationReceipts.ListAsync(scenario.Operation.OperationId)).Count);
        Assert.IsNotNull(await scenario.Db.DeletedUserBarriers.GetAsync(scenario.User.UId));
    }

    [TestMethod]
    public async Task DeletionReceipt_CommitsWithCleanup_AndSurvivesLogoutDuplicateAndReopen()
    {
        await using var scenario = await RevocationReceiptScenario.CreateAsync();
        var result = await scenario.Inbox.StoreAndApplyAsync(scenario.Operation, scenario.Peers[0].LocalDeviceId);
        Assert.AreEqual(UserControlOperationReceiptState.Applied, result.State);
        Assert.IsNull(await scenario.Db.Users.GetByIdAsync(scenario.User.UId));
        Assert.IsNotNull(await scenario.Db.DeletedUserBarriers.GetAsync(scenario.User.UId));
        var stored = (await scenario.Db.RevocationReceipts.ListAsync(scenario.Operation.OperationId)).Single();
        var receipt = RevocationDeliveryReceiptUtil.Deserialize(stored.Payload);
        Assert.AreEqual(RevocationReceiptKind.Applied, receipt.Kind);
        Assert.AreEqual(scenario.Peers[1].OriginInstanceId, receipt.RecipientOriginInstanceId);
        RevocationDeliveryReceiptUtil.Verify(receipt, scenario.Operation, scenario.Members[1]);
        await scenario.Inbox.StoreAndApplyAsync(scenario.Operation, scenario.Peers[0].LocalDeviceId);
        CollectionAssert.AreEqual(stored.ReceiptHash,
            (await scenario.Db.RevocationReceipts.ListAsync(scenario.Operation.OperationId)).Single().ReceiptHash);
        // Simulates process loss after commit and before the network reply.
        using var reopened = scenario.Db.OpenSession();
        var durable = new RevocationReceiptRepository(reopened);
        Assert.AreEqual(1, (await durable.ListAsync(scenario.Operation.OperationId)).Count);
        Assert.IsNotNull(await durable.GetEvidenceAsync(scenario.Operation.OperationId));
        Assert.IsNotNull(await scenario.Db.UserControlOperations.GetByIdAsync(scenario.Operation.OperationId));
    }

    [TestMethod]
    public async Task FailedDeletion_NeverSignsAppliedReceipt_ThenPendingRetryCreatesIt()
    {
        await using var scenario = await RevocationReceiptScenario.CreateAsync();
        var signCalls = 0;
        var sign = scenario.Peers[1].SignHandler!;
        scenario.Peers[1].SignHandler = bytes => { signCalls++; return sign(bytes); };
        var failingInbox = scenario.CreateInbox(new FailingCleanup());
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            failingInbox.StoreAndApplyAsync(scenario.Operation, scenario.Peers[0].LocalDeviceId));
        Assert.AreEqual(0, signCalls);
        Assert.AreEqual(0, (await scenario.Db.RevocationReceipts.ListAsync(scenario.Operation.OperationId)).Count);
        Assert.IsNull(await scenario.Db.RevocationReceipts.GetEvidenceAsync(scenario.Operation.OperationId));
        Assert.AreEqual(UserControlOperationStatus.StoredPending,
            (await scenario.Db.UserControlOperations.GetByIdAsync(scenario.Operation.OperationId))!.Status);
        Assert.IsNotNull(await scenario.Db.DeletedUserBarriers.GetAsync(scenario.User.UId));
        await scenario.Inbox.TryApplyStoredAsync(scenario.Operation.OperationId);
        Assert.AreEqual(1, (await scenario.Db.RevocationReceipts.ListAsync(scenario.Operation.OperationId)).Count);
    }

    [TestMethod]
    public async Task DeletionWhoseSignedSummaryOmitsLocalMember_AppliesWithoutFabricatingReceipt()
    {
        await using var scenario = await RevocationReceiptScenario.CreateAsync();
        scenario.Operation.OperationPayload = UserControlOperationEnvelopeUtil.SerializeAccountDeletionPayload(
            UserControlOperationEnvelopeUtil.CreateAccountDeletionPayload(scenario.User,
                scenario.Members.Where(m => m.DeviceId != scenario.Peers[1].LocalDeviceId).ToArray()));
        UserControlOperationEnvelopeUtil.FillOriginAuthentication(scenario.Operation, scenario.Peers[0]);
        var result = await scenario.Inbox.StoreAndApplyAsync(scenario.Operation, scenario.Peers[0].LocalDeviceId);
        Assert.AreEqual(UserControlOperationReceiptState.Applied, result.State);
        Assert.IsNull(await scenario.Db.Users.GetByIdAsync(scenario.User.UId));
        Assert.IsNotNull(await scenario.Db.DeletedUserBarriers.GetAsync(scenario.User.UId));
        Assert.AreEqual(0, (await scenario.Db.RevocationReceipts.ListAsync(scenario.Operation.OperationId)).Count);
        Assert.IsNotNull(await scenario.Db.RevocationReceipts.GetEvidenceAsync(scenario.Operation.OperationId));
    }

    [TestMethod]
    public async Task ReceiptWriteFailure_RollsBackCleanupAndReceipt_ThenRetriesSafely()
    {
        await using var scenario = await RevocationReceiptScenario.CreateAsync();
        using (var command = await scenario.Db.UnitOfWork.CreateCommandAsync("""
            CREATE TRIGGER RejectReceipt BEFORE INSERT ON "RevocationDeliveryReceipts"
            BEGIN SELECT RAISE(ABORT, 'injected-receipt-write-failure'); END;
            """)) await command.ExecuteNonQueryAsync();
        var failure = await Assert.ThrowsExactlyAsync<SqliteException>(() =>
            scenario.Inbox.StoreAndApplyAsync(scenario.Operation, scenario.Peers[0].LocalDeviceId));
        StringAssert.Contains(failure.Message, "injected-receipt-write-failure");
        await AssertDeletionRemainsPendingAsync(scenario);
        using (var command = await scenario.Db.UnitOfWork.CreateCommandAsync("DROP TRIGGER RejectReceipt;"))
            await command.ExecuteNonQueryAsync();
        var retry = await scenario.Inbox.TryApplyStoredAsync(scenario.Operation.OperationId);
        Assert.AreEqual(UserControlOperationReceiptState.Applied, retry.State);
        using var readback = scenario.Db.OpenSession();
        Assert.IsNull(await new UserRepository(readback).GetDetachedByIdAsync(scenario.User.UId));
        Assert.HasCount(1, await new RevocationReceiptRepository(readback).ListAsync(scenario.Operation.OperationId));
    }

    private static async Task AssertDeletionRemainsPendingAsync(RevocationReceiptScenario scenario)
    {
        using var readback = scenario.Db.OpenSession();
        var receipts = new RevocationReceiptRepository(readback);
        var operation = await new UserControlOperationRepository(readback).GetByIdAsync(scenario.Operation.OperationId);

        Assert.IsNotNull(await new UserRepository(readback).GetDetachedByIdAsync(scenario.User.UId));
        Assert.IsNotNull(await new DeletedUserBarrierRepository(readback).GetAsync(scenario.User.UId));
        Assert.IsNotNull(operation);
        Assert.AreEqual(UserControlOperationStatus.StoredPending, operation.Status);
        Assert.IsEmpty(await receipts.ListAsync(scenario.Operation.OperationId));
        Assert.IsNull(await receipts.GetEvidenceAsync(scenario.Operation.OperationId));
    }

    [TestMethod]
    public async Task ThreeDeviceRelay_VerifiesOriginalRecipient_AndDoesNotInventOfflineReceipts()
    {
        await using var scenario = await RevocationReceiptScenario.CreateAsync(peerCount: 5);
        await scenario.Inbox.StoreAndApplyAsync(scenario.Operation, scenario.Peers[0].LocalDeviceId);
        var allowed = new HashSet<Guid> { scenario.Operation.OperationId };
        // C signs; B forwards unchanged. Transport identity is deliberately absent from the receipt.
        var fromC = RevocationDeliveryReceiptUtil.Create(scenario.Operation, scenario.Members[2],
            RevocationReceiptKind.Applied, scenario.Peers[2]);
        var payload = RevocationDeliveryReceiptUtil.Serialize(fromC);
        using var authorSession = scenario.Db.OpenSession();
        var atAuthor = scenario.ReceiptsFor(authorSession, scenario.Peers[0]);
        await atAuthor.StoreAsync([payload], allowed);
        await atAuthor.StoreAsync([payload], allowed); // lost ACK and resend
        var rows = await scenario.Db.RevocationReceipts.ListAsync(scenario.Operation.OperationId);
        Assert.AreEqual(2, rows.Count);
        Assert.IsFalse(rows.Any(row => row.RecipientDeviceId == scenario.Peers[3].LocalDeviceId));
        Assert.IsFalse(rows.Any(row => row.RecipientDeviceId == scenario.Peers[4].LocalDeviceId));
        CollectionAssert.AreEqual(payload, rows.Single(row => row.RecipientDeviceId == scenario.Peers[2].LocalDeviceId).Payload);
        // Offline recipients return in reverse order; duplicates do not affect the evidence set.
        foreach (var index in new[] { 4, 3, 0 })
        {
            var returning = RevocationDeliveryReceiptUtil.Create(scenario.Operation, scenario.Members[index],
                RevocationReceiptKind.Applied, scenario.Peers[index]);
            await atAuthor.StoreAsync([RevocationDeliveryReceiptUtil.Serialize(returning)], allowed);
        }
        Assert.AreEqual(5, (await atAuthor.GetInventoryAsync(scenario.Operation.OperationId)).Count);
        // Receipt count alone never proves completion; signed membership and custody are also required.
        Assert.IsTrue(await scenario.Db.UserControlOperations.HasAppliedRevocationAsync());
    }

    [TestMethod]
    public async Task Import_RejectsForgedAndReplayedReceiptsWithoutChangingProgress()
    {
        await using var scenario = await RevocationReceiptScenario.CreateAsync();
        await scenario.Inbox.StoreAndApplyAsync(scenario.Operation, scenario.Peers[0].LocalDeviceId);
        var allowed = new HashSet<Guid> { scenario.Operation.OperationId };
        var original = RevocationDeliveryReceiptUtil.Create(scenario.Operation, scenario.Members[0],
            RevocationReceiptKind.Applied, scenario.Peers[0]);
        var mutations = new Action<RevocationDeliveryReceipt>[]
        {
            r => r.Signature[0] ^= 1, r => r.OperationHash[0] ^= 1, r => r.UserId = Guid.NewGuid(),
            r => r.OperationId = Guid.NewGuid(), r => r.RecipientDeviceId = scenario.Peers[1].LocalDeviceId,
            r => r.RecipientOriginInstanceId = Guid.NewGuid(), r => r.RecipientAuthorizationId = Guid.NewGuid(),
            r => r.SignPublicKey[0] ^= 1, r => r.KeyEpoch++, r => r.MembershipEpoch++,
            r => r.Kind = RevocationReceiptKind.DurablyStored, r => r.OperationType = UserControlOperationType.DeviceRemoval
        };
        foreach (var mutate in mutations)
        {
            var forged = RevocationDeliveryReceiptUtil.Deserialize(RevocationDeliveryReceiptUtil.Serialize(original));
            mutate(forged);
            var rejected = false;
            try { await scenario.Receipts.StoreAsync([RevocationDeliveryReceiptUtil.Serialize(forged)], allowed); }
            catch (Exception ex) when (ex is InvalidDataException or UnauthorizedAccessException) { rejected = true; }
            Assert.IsTrue(rejected, "A modified signed field must not be accepted.");
            Assert.AreEqual(1, (await scenario.Db.RevocationReceipts.ListAsync(scenario.Operation.OperationId)).Count);
        }
        Assert.ThrowsExactly<UnauthorizedAccessException>(() => RevocationDeliveryReceiptUtil.Create(
            scenario.Operation, scenario.Members[0], RevocationReceiptKind.Applied, scenario.Peers[1]));
    }

    [TestMethod]
    public async Task StoredReceipt_RemainsDistinctFromApplied_AndUnknownOperationWaitsForApplication()
    {
        await using var scenario = await RevocationReceiptScenario.CreateAsync();
        var receipt = RevocationDeliveryReceiptUtil.Create(scenario.Operation, scenario.Members[0],
            RevocationReceiptKind.DurablyStored, scenario.Peers[0]);
        var allowed = new HashSet<Guid> { scenario.Operation.OperationId };
        await Assert.ThrowsExactlyAsync<SyncStateUnavailableException>(() => scenario.Receipts.StoreAsync(
            [RevocationDeliveryReceiptUtil.Serialize(receipt)], allowed));
        await scenario.Inbox.StoreAndApplyAsync(scenario.Operation, scenario.Peers[0].LocalDeviceId);
        await scenario.Receipts.StoreAsync([RevocationDeliveryReceiptUtil.Serialize(receipt)], allowed);
        var rows = await scenario.Db.RevocationReceipts.ListAsync(scenario.Operation.OperationId);
        Assert.AreEqual(1, rows.Count(r => r.Kind == RevocationReceiptKind.DurablyStored));
        Assert.IsFalse(rows.Any(r => r.RecipientDeviceId == scenario.Peers[0].LocalDeviceId && r.Kind == RevocationReceiptKind.Applied));
        var applied = RevocationDeliveryReceiptUtil.Create(scenario.Operation, scenario.Members[0],
            RevocationReceiptKind.Applied, scenario.Peers[0]);
        await scenario.Receipts.StoreAsync([RevocationDeliveryReceiptUtil.Serialize(applied)], allowed);
        Assert.AreEqual(3, (await scenario.Receipts.GetInventoryAsync(scenario.Operation.OperationId)).Count);
    }

    [TestMethod]
    public async Task HistoryReplacement_PreservesEvidence_WithoutAdvertisingOldNamespaceOrReassigningReceipts()
    {
        await using var scenario = await RevocationReceiptScenario.CreateAsync();
        await scenario.Inbox.StoreAndApplyAsync(scenario.Operation, scenario.Peers[0].LocalDeviceId);
        var before = (await scenario.Db.RevocationReceipts.ListAsync(scenario.Operation.OperationId)).Single();
        // Exercise the same live-table deletion boundary used by confirmed history reset.
        scenario.Db.UserControlOperations.DeleteRange(await scenario.Db.UserControlOperations.ListForUserAsync(scenario.User.UId));
        scenario.Db.UserMembershipAuthorizations.DeleteRange(await scenario.Db.UserMembershipAuthorizations.ListForUserAsync(scenario.User.UId));
        await scenario.Db.UnitOfWork.FlushWritesAsync();
        Assert.IsNotNull(await scenario.Db.RevocationReceipts.GetEvidenceAsync(scenario.Operation.OperationId));
        CollectionAssert.AreEqual(before.Payload, (await scenario.Db.RevocationReceipts.ListAsync(scenario.Operation.OperationId)).Single().Payload);
        Assert.AreEqual(0, (await scenario.Receipts.GetInventoryAsync(scenario.Operation.OperationId)).Count);
        var newInstallation = RevocationDeliveryReceiptUtil.Deserialize(before.Payload);
        newInstallation.RecipientOriginInstanceId = Guid.NewGuid();
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => scenario.Receipts.StoreAsync(
            [RevocationDeliveryReceiptUtil.Serialize(newInstallation)], new HashSet<Guid> { scenario.Operation.OperationId }));
        // The frozen old signing identity still verifies old evidence after live history is gone.
        var replacementGenesis = RevocationDeliveryReceiptUtil.Deserialize(before.Payload);
        replacementGenesis.RecipientAuthorizationId = Guid.NewGuid();
        replacementGenesis.Signature = scenario.Peers[1].Sign(RevocationDeliveryReceiptUtil.SigningBytes(replacementGenesis));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => scenario.Receipts.StoreAsync(
            [RevocationDeliveryReceiptUtil.Serialize(replacementGenesis)], new HashSet<Guid> { scenario.Operation.OperationId }));
        var oldReceipt = RevocationDeliveryReceiptUtil.Create(scenario.Operation, scenario.Members[0],
            RevocationReceiptKind.Applied, scenario.Peers[0]);
        await scenario.Receipts.StoreAsync([RevocationDeliveryReceiptUtil.Serialize(oldReceipt)],
            new HashSet<Guid> { scenario.Operation.OperationId });
        Assert.IsNotNull(await scenario.Db.DeletedUserBarriers.GetAsync(scenario.User.UId));
    }

    [TestMethod]
    public async Task InstallationRetiredBeforeRevocation_CannotProduceAnApplicationReceipt()
    {
        await using var scenario = await RevocationReceiptScenario.CreateAsync();
        var retired = (await scenario.Db.UserMembershipAuthorizations.GetByIdAsync(scenario.Members[1].AuthorizationId))!;
        retired.IsActive = false; retired.EndedMembershipEpoch = 3; retired.MaximumKeyEpoch = 1;
        scenario.Db.UserMembershipAuthorizations.Update(retired);
        scenario.Members[1] = retired;
        scenario.User.MembershipEpoch = 3; scenario.User.GenerateIntegrityHash();
        scenario.Db.Users.Update(scenario.User);
        await scenario.Db.UnitOfWork.FlushWritesAsync();
        scenario.Operation.PreviousMembershipEpoch = 3; scenario.Operation.ResultingMembershipEpoch = 3;
        scenario.Operation.OperationPayload = UserControlOperationEnvelopeUtil.SerializeAccountDeletionPayload(
            UserControlOperationEnvelopeUtil.CreateAccountDeletionPayload(scenario.User, scenario.Members));
        UserControlOperationEnvelopeUtil.FillOriginAuthentication(scenario.Operation, scenario.Peers[0]);
        var result = await scenario.Inbox.StoreAndApplyAsync(scenario.Operation, scenario.Peers[0].LocalDeviceId);
        Assert.AreEqual(UserControlOperationReceiptState.Applied, result.State);
        Assert.AreEqual(0, (await scenario.Db.RevocationReceipts.ListAsync(scenario.Operation.OperationId)).Count);
        Assert.ThrowsExactly<InvalidDataException>(() => RevocationDeliveryReceiptUtil.Create(
            scenario.Operation, retired, RevocationReceiptKind.Applied, scenario.Peers[1]));
    }

    [TestMethod]
    public async Task Quarantine_DoesNotAdvertisePreviouslyAppliedReceipts()
    {
        await using var scenario = await RevocationReceiptScenario.CreateAsync();
        await scenario.Inbox.StoreAndApplyAsync(scenario.Operation, scenario.Peers[0].LocalDeviceId);
        var row = (await scenario.Db.UserControlOperations.GetByIdAsync(scenario.Operation.OperationId))!;
        row.Status = UserControlOperationStatus.Quarantined;
        scenario.Db.UserControlOperations.Update(row);
        await scenario.Db.UnitOfWork.FlushWritesAsync();
        Assert.AreEqual(0, (await scenario.Receipts.GetInventoryAsync(row.OperationId)).Count);
        Assert.AreEqual(1, (await scenario.Db.RevocationReceipts.ListAsync(row.OperationId)).Count);
    }

    [TestMethod]
    public async Task RemovedTarget_CanSignOnlyForItsExactHistoricalInstallation()
    {
        await using var scenario = await RevocationReceiptScenario.CreateAsync();
        var recipient = scenario.Members[1];
        var removed = scenario.Peers[1];
        var payload = new DeviceRemovalPayload
        {
            UserId = scenario.User.UId, RemovedDeviceId = removed.LocalDeviceId, KeyEpoch = 1,
            PreviousMembershipEpoch = 2, ResultingMembershipEpoch = 3,
            Origins = [new DeviceRemovalOriginCutoffPayload
            {
                AuthorizationId = recipient.AuthorizationId, OriginInstanceId = recipient.OriginInstanceId,
                UserKeyEpoch = 1, HighestAcceptedControlSequence = 0, HighestAcceptedSnapshotRevision = 0,
                SignPublicKeyHash = recipient.SignPublicKeyHash, AdditionOperationId = recipient.AdditionOperationId,
                AdditionOperationHash = recipient.AdditionOperationHash
            }]
        };
        UserControlOperationEnvelopeUtil.FinalizeDeviceRemovalPayload(payload);
        var operation = scenario.Operation;
        operation.OperationType = UserControlOperationType.DeviceRemoval;
        operation.ResultingMembershipEpoch = 3;
        operation.OperationPayload = UserControlOperationEnvelopeUtil.SerializeDeviceRemovalPayload(payload);
        UserControlOperationEnvelopeUtil.FillOriginAuthentication(operation, scenario.Peers[0]);
        await scenario.Inbox.StoreAndApplyAsync(operation, scenario.Peers[0].LocalDeviceId);
        var auth = (await scenario.Db.UserMembershipAuthorizations.GetByIdAsync(recipient.AuthorizationId))!;
        Assert.IsFalse(auth.IsActive);
        Assert.AreEqual(3L, auth.EndedMembershipEpoch);
        var row = (await scenario.Db.RevocationReceipts.ListAsync(operation.OperationId)).Single();
        RevocationDeliveryReceiptUtil.Verify(RevocationDeliveryReceiptUtil.Deserialize(row.Payload), operation, auth);
        // Receipt authority at the removal's base epoch does not authorize post-cutoff control traffic.
        var later = new UserControlOperationEnvelope
        {
            OperationId = Guid.NewGuid(), UserId = scenario.User.UId, OperationType = UserControlOperationType.AccountDeletion,
            OriginDeviceId = removed.LocalDeviceId, OriginInstanceId = removed.OriginInstanceId, OriginSequence = 1,
            PreviousKeyEpoch = 1, ResultingKeyEpoch = 1, PreviousMembershipEpoch = 2, ResultingMembershipEpoch = 2,
            CreatedAtUtc = DateTimeOffset.UtcNow, OperationPayload = scenario.DeletionPayload
        };
        UserControlOperationEnvelopeUtil.FillOriginAuthentication(later, removed);
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => scenario.Membership.VerifyControlAuthorAsync(later));
    }

    [TestMethod]
    public async Task ReceiptExchange_RequestsOnlyUnknownEvidence_AndConvergesWithoutResendingKnownPayloads()
    {
        await using var scenario = await RevocationReceiptScenario.CreateAsync();
        await scenario.Inbox.StoreAndApplyAsync(scenario.Operation, scenario.Peers[0].LocalDeviceId);
        var fromA = RevocationDeliveryReceiptUtil.Create(scenario.Operation, scenario.Members[0], RevocationReceiptKind.Applied, scenario.Peers[0]);
        var inventory = await scenario.Receipts.GetInventoryAsync(scenario.Operation.OperationId);
        var localUser = UserInventory(scenario, inventory);
        var remoteUser = UserInventory(scenario, [RevocationReceiptRules.ToInventory(fromA)]);
        var missing = RevocationReceiptRules.FindMissingReceipts([localUser], [remoteUser]);
        Assert.AreEqual(1, missing.Count);
        var allowed = new HashSet<Guid> { scenario.Operation.OperationId };
        await scenario.Receipts.StoreAsync([RevocationDeliveryReceiptUtil.Serialize(fromA)], allowed);
        localUser = UserInventory(scenario, await scenario.Receipts.GetInventoryAsync(scenario.Operation.OperationId));
        Assert.AreEqual(0, RevocationReceiptRules.FindMissingReceipts([localUser], [remoteUser]).Count);
        var payloads = await scenario.Receipts.BuildRequestedAsync(missing, allowed);
        Assert.AreEqual(1, payloads.Count);
        CollectionAssert.AreEqual(RevocationDeliveryReceiptUtil.Serialize(fromA), payloads[0]);
        var conflicting = remoteUser.Clone(); conflicting.Receipts[0].ReceiptHash = ByteString.CopyFrom(new byte[32]);
        Assert.ThrowsExactly<InvalidDataException>(() => RevocationReceiptRules.FindMissingReceipts([localUser], [conflicting]));
        remoteUser.UserId = Guid.NewGuid().ToString("N");
        Assert.ThrowsExactly<InvalidDataException>(() => RevocationReceiptRules.FindMissingReceipts([localUser], [remoteUser]));
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => scenario.Receipts.BuildRequestedAsync(missing, new HashSet<Guid>()));
    }

    [TestMethod]
    public async Task ReceiptExchange_BoundsBatches_AndRejectsUnsolicitedOrMissingResponses()
    {
        await using var scenario = await RevocationReceiptScenario.CreateAsync();
        await scenario.Inbox.StoreAndApplyAsync(scenario.Operation, scenario.Peers[0].LocalDeviceId);
        var receipts = await scenario.Receipts.GetInventoryAsync(scenario.Operation.OperationId);
        var anti = new UserControlOperationAntiEntropyService(null!, null!, null!, null!, null!, null!);
        var request = new UserControlOperationInventoryExchangeRequest();
        request.RequestedReceipts.Add(receipts[0]);
        await Assert.ThrowsExactlyAsync<SyncStateUnavailableException>(() => anti.AcceptReceiptReplyAsync(
            scenario.Peers[0].LocalDeviceId, request, new UserControlOperationInventoryExchangeReply()));
        var unsolicited = new UserControlOperationInventoryExchangeReply();
        unsolicited.ReceiptResponses.Add(ByteString.CopyFrom((await scenario.Db.RevocationReceipts.ListAsync(scenario.Operation.OperationId))[0].Payload));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => anti.AcceptReceiptReplyAsync(
            scenario.Peers[0].LocalDeviceId, new UserControlOperationInventoryExchangeRequest(), unsolicited));
        var excessive = Enumerable.Repeat(receipts[0], SyncConstants.MaxRevocationReceiptsPerCall + 1).ToArray();
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => scenario.Receipts.BuildRequestedAsync(excessive,
            new HashSet<Guid> { scenario.Operation.OperationId }));
        Assert.ThrowsExactly<InvalidDataException>(() => RevocationDeliveryReceiptUtil.Deserialize(new byte[SyncConstants.MaxRevocationReceiptBytes + 1]));
        Assert.ThrowsExactly<InvalidDataException>(() => RevocationDeliveryReceiptUtil.Deserialize("{}"u8));
        Assert.ThrowsExactly<InvalidDataException>(() => RevocationDeliveryReceiptUtil.Deserialize("null"u8));
        var remote = UserInventory(scenario, []);
        for (var i = 0; i < SyncConstants.MaxRevocationReceiptsPerCall + 1; i++)
        {
            var entry = receipts[0].Clone(); entry.RecipientAuthorizationId = Guid.NewGuid().ToString("N"); remote.Receipts.Add(entry);
        }
        Assert.AreEqual(SyncConstants.MaxRevocationReceiptsPerCall, RevocationReceiptRules.FindMissingReceipts(
            [UserInventory(scenario, [])], [remote]).Count);
    }

    [TestMethod]
    public async Task EvidenceStagingRequiresTransaction_AndRollbackNeverLeaksReceipt()
    {
        await using var scenario = await RevocationReceiptScenario.CreateAsync();
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => scenario.Receipts.StageAppliedAsync(scenario.Operation));
        await using (var transaction = await scenario.Db.UnitOfWork.BeginTransactionAsync())
        {
            await scenario.Receipts.StageAppliedAsync(scenario.Operation);
            await scenario.Db.UnitOfWork.FlushWritesAsync();
            Assert.IsNotNull(await scenario.Db.RevocationReceipts.GetEvidenceAsync(scenario.Operation.OperationId));
            Assert.AreEqual(1, (await scenario.Db.RevocationReceipts.ListAsync(scenario.Operation.OperationId)).Count);
            await transaction.RollbackAsync();
        }
        // This fixture uses SQLite shared-cache memory: a concurrent read of the
        // uncommitted table blocks. Verify independent persisted state after rollback.
        using var otherSession = scenario.Db.OpenSession();
        var persisted = new RevocationReceiptRepository(otherSession);
        Assert.IsNull(await persisted.GetEvidenceAsync(scenario.Operation.OperationId));
        Assert.AreEqual(0, (await persisted.ListAsync(scenario.Operation.OperationId)).Count);
        Assert.IsNull(await scenario.Db.RevocationReceipts.GetEvidenceAsync(scenario.Operation.OperationId));
        Assert.AreEqual(0, (await scenario.Db.RevocationReceipts.ListAsync(scenario.Operation.OperationId)).Count);
    }

    private static UserControlOperationUserInventory UserInventory(RevocationReceiptScenario scenario, IEnumerable<RevocationReceiptInventoryEntry> receipts)
    {
        var user = new UserControlOperationUserInventory { UserId = scenario.User.UId.ToString("N") };
        user.Operations.Add(new UserControlOperationInventoryEntry { OperationId = scenario.Operation.OperationId.ToString("N") });
        user.Receipts.AddRange(receipts);
        return user;
    }

    private sealed class FailingCleanup : IUserAccountDeletionCleanupService
    {
        public Task DeleteCanonicalAndPendingStateAsync(Guid userId, CancellationToken ct = default) =>
            throw new InvalidOperationException("injected-cleanup-failure");

        public Task DeleteDisconnectedProfileAsync(User user, CancellationToken ct = default) =>
            throw new InvalidOperationException("injected-cleanup-failure");
    }
}
