using PasswordManagerLocal.Common.Backend.Persistence;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using PasswordManagerLocal.Common.Backend.Constants;
using PasswordManagerLocal.Common.Backend.Internal.Sync;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Repositories;
using PasswordManagerLocal.Common.Backend.Services;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Sync.Snapshots;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using PasswordManagerLocal.Common.Tests.TestInfrastructure.Services.TestDoubles;

namespace PasswordManagerLocal.Common.Tests.Backend.Persistence;

[TestClass]
[TestCategory("Backend")]
[TestCategory("Integration")]
public sealed class SqliteSnapshotRecoveryRepositoryTests
{
    [TestMethod]
    public async Task SnapshotQueries_KeepExactRevisionAndQuarantineSemantics()
    {
        await using var baseline = await SqliteRepositoryTestDatabase.CreateAsync();
        var user = await AddUserAsync(baseline);
        using var session = baseline.OpenSession();
        using var otherSession = baseline.OpenSession();
        var snapshots = new UserSyncSnapshotRepository(session);
        var other = new UserSyncSnapshotRepository(otherSession);
        var pending = Snapshot(user, UserSyncSnapshotStatus.Pending);
        var candidate = Snapshot(user, UserSyncSnapshotStatus.RecoveryCandidate);
        candidate.MembershipEpoch++;
        var fork = Snapshot(user, UserSyncSnapshotStatus.IsolatedFork);
        await snapshots.AddAsync(pending);
        await snapshots.AddAsync(candidate);
        await snapshots.AddAsync(fork);
        await session.FlushWritesAsync();

        Assert.AreEqual(pending.Id, (await snapshots.ListPendingAsync(user.UId, user.KeyEpoch, user.MembershipEpoch)).Single().Id);
        Assert.AreEqual(2, (await snapshots.ListPendingForKeyEpochAsync(user.UId, user.KeyEpoch)).Count);
        CollectionAssert.AreEqual(
            new[] { pending, candidate }.OrderBy(row => row.OriginDeviceId).ThenBy(row => row.OriginInstanceId)
                .Select(row => row.Id).ToArray(),
            (await snapshots.ListRecoveryEvidenceAsync(user.UId, user.KeyEpoch)).Select(row => row.Id).ToArray());
        Assert.IsTrue(await snapshots.HasIsolatedForkAsync(user.UId, user.KeyEpoch, user.MembershipEpoch));
        Assert.IsNull(await snapshots.GetLatestLocalAsync(user.UId, pending.OriginDeviceId, pending.OriginInstanceId, user.KeyEpoch));

        var stale = (await snapshots.GetExactAsync(user.UId, pending.OriginDeviceId, pending.OriginInstanceId, user.KeyEpoch, 1))!;
        var replacement = (await other.GetAsync(user.UId, pending.OriginDeviceId, pending.OriginInstanceId, user.KeyEpoch))!;
        replacement.OriginRevision = 2;
        replacement.SnapshotHash = [0x39];
        replacement.EnvelopePayload = [0x45];
        other.Update(replacement);
        await otherSession.FlushWritesAsync();

        stale.Status = UserSyncSnapshotStatus.IsolatedCorrupt;
        snapshots.Update(stale);
        var conflict = await Assert.ThrowsExactlyAsync<StorageWriteException>(() => session.FlushWritesAsync());
        Assert.AreEqual(StorageWriteFailureKind.StaleRow, conflict.Kind);
        Assert.AreEqual(typeof(UserSyncSnapshot), conflict.RowType);
        Assert.IsNull(await snapshots.GetExactAsync(user.UId, pending.OriginDeviceId, pending.OriginInstanceId, user.KeyEpoch, 1));
        var durable = (await snapshots.GetExactAsync(user.UId, pending.OriginDeviceId, pending.OriginInstanceId, user.KeyEpoch, 2))!;
        Assert.AreEqual(UserSyncSnapshotStatus.Pending, durable.Status);
        CollectionAssert.AreEqual(replacement.EnvelopePayload, durable.EnvelopePayload);
    }


    [TestMethod]
    public async Task RevisionKnowledge_ReusesPendingOriginEpochAndRetainsSeparateEpochs()
    {
        await using var baseline = await SqliteRepositoryTestDatabase.CreateAsync();
        var user = await AddUserAsync(baseline);
        using var session = baseline.OpenSession();
        var knowledge = new UserRevisionKnowledgeRepository(session);
        var first = new UserRevisionKnowledge
        {
            UserId = user.UId, OriginDeviceId = Guid.NewGuid(), OriginInstanceId = Guid.NewGuid(),
            UserKeyEpoch = user.KeyEpoch, HighestMergedRevision = 2
        };
        await knowledge.AddAsync(first);
        var pending = (await knowledge.GetAsync(user.UId, first.OriginDeviceId, first.OriginInstanceId, user.KeyEpoch))!;
        Assert.AreSame(first, pending);
        pending.HighestMergedRevision = 4;
        knowledge.Update(pending);
        await knowledge.AddAsync(new UserRevisionKnowledge
        {
            UserId = user.UId, OriginDeviceId = first.OriginDeviceId, OriginInstanceId = first.OriginInstanceId,
            UserKeyEpoch = user.KeyEpoch + 1, HighestStoredRevision = 1, HighestStoredSnapshotHash = [0x41]
        });
        Assert.AreEqual(2, await session.FlushWritesAsync());

        var epochs = await baseline.UserRevisionKnowledge.ListForOriginAsync(user.UId, first.OriginDeviceId, first.OriginInstanceId);
        CollectionAssert.AreEqual(new[] { user.KeyEpoch, user.KeyEpoch + 1 }, epochs.Select(row => row.UserKeyEpoch).ToArray());
        Assert.AreEqual(4L, epochs[0].HighestMergedRevision);
        Assert.AreEqual(0L, epochs[0].HighestStoredRevision);
        Assert.AreEqual(1L, epochs[1].HighestStoredRevision);
    }


    [TestMethod]
    public async Task MergedSnapshotKnowledge_CoverageDoesNotClaimExactSnapshotStorage()
    {
        await using var database = await SqliteRepositoryTestDatabase.CreateAsync();
        var user = await AddUserAsync(database);
        var time = new ManualTimeProvider { UtcNow = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero) };
        var knowledge = database.UserRevisionKnowledge;
        var tracker = new MergedSnapshotKnowledge(knowledge, time);
        var covered = new UserRevisionKnowledge
        {
            UserId = user.UId,
            OriginDeviceId = Guid.NewGuid(),
            OriginInstanceId = Guid.NewGuid(),
            UserKeyEpoch = user.KeyEpoch,
            HighestStoredRevision = 2,
            HighestStoredSnapshotHash = Enumerable.Repeat((byte)0x22, SyncConstants.SyncDeltaPayloadHashBytes).ToArray(),
            HighestMergedRevision = 2
        };
        await knowledge.AddAsync(covered);
        await database.UnitOfWork.FlushWritesAsync();

        var envelope = new UserSnapshotEnvelope
        {
            UserId = user.UId,
            OriginDeviceId = Guid.NewGuid(),
            OriginInstanceId = Guid.NewGuid(),
            UserKeyEpoch = user.KeyEpoch,
            OriginRevision = 6,
            SnapshotHash = Enumerable.Repeat((byte)0x66, SyncConstants.SyncDeltaPayloadHashBytes).ToArray(),
            Coverage =
            [
                new UserSnapshotCoverageEntry
                {
                    OriginDeviceId = covered.OriginDeviceId,
                    OriginInstanceId = covered.OriginInstanceId,
                    UserKeyEpoch = user.KeyEpoch,
                    OriginRevision = 5
                }
            ]
        };

        await tracker.RecordAsync(envelope, CancellationToken.None);
        await database.UnitOfWork.FlushWritesAsync();

        var stored = await knowledge.GetAsync(user.UId, envelope.OriginDeviceId, envelope.OriginInstanceId, user.KeyEpoch);
        Assert.IsNotNull(stored);
        Assert.AreEqual(6L, stored.HighestStoredRevision);
        Assert.AreEqual(6L, stored.HighestMergedRevision);
        CollectionAssert.AreEqual(envelope.SnapshotHash, stored.HighestStoredSnapshotHash);
        Assert.AreEqual(time.UtcNow, stored.LastUpdatedAtUtc);
        var coveredResult = await knowledge.GetAsync(user.UId, covered.OriginDeviceId, covered.OriginInstanceId, user.KeyEpoch);
        Assert.IsNotNull(coveredResult);
        Assert.AreEqual(2L, coveredResult.HighestStoredRevision);
        Assert.AreEqual(5L, coveredResult.HighestMergedRevision);
        CollectionAssert.AreEqual(covered.HighestStoredSnapshotHash, coveredResult.HighestStoredSnapshotHash);
    }


    [TestMethod]
    public async Task FaultQueries_MatchNullableScopeAndPendingRecoveryState()
    {
        await using var baseline = await SqliteRepositoryTestDatabase.CreateAsync();
        var user = await AddUserAsync(baseline);
        using var session = baseline.OpenSession();
        var faults = new UserSyncFaultRepository(session);
        var service = new UserSyncFaultService(faults);
        var descriptor = new UserSyncFaultDescriptor
        {
            UserId = user.UId,
            Scope = UserSyncFaultScope.LocalCanonical,
            Kind = UserSyncFaultKind.CanonicalCheckpointMismatch,
            Status = UserSyncHealthStatus.AwaitingEvidence,
            BlocksPublishing = true,
            DiagnosticCode = "checkpoint-mismatch"
        };
        var recorded = await service.RecordAsync(descriptor);
        var repeated = await service.RecordAsync(descriptor with { DiagnosticCode = "checkpoint-still-mismatched" });
        Assert.AreSame(recorded, repeated);
        Assert.IsTrue(await faults.HasBlockingPublishingFaultAsync(user.UId));

        var now = new DateTimeOffset(2026, 11, 7, 20, 0, 0, TimeSpan.Zero);
        recorded.NextRecoveryAttemptAtUtc = now.AddMinutes(1);
        faults.Update(recorded);
        Assert.AreEqual(1, await session.FlushWritesAsync());
        Assert.AreEqual(0, (await faults.ListRecoverableLocalCanonicalAsync(now)).Count);
        Assert.AreEqual(recorded.Id, (await faults.ListRecoverableLocalCanonicalAsync(now.AddMinutes(1))).Single().Id);

        await service.MarkLocalCanonicalRecoveredAsync(user.UId);
        Assert.IsFalse(await faults.HasBlockingPublishingFaultAsync(user.UId));
        Assert.IsNull(await faults.GetActiveAsync(user.UId, descriptor.Scope, descriptor.Kind, null, null, null));
        await session.FlushWritesAsync();
        Assert.AreEqual(UserSyncHealthStatus.Recovered, (await baseline.UserSyncFaults.ListForUserAsync(user.UId)).Single().Status);
    }


    [TestMethod]
    [TestCategory("Recovery")]
    [TestCategory("Security")]
    public async Task ForkExistence_IsProfileScopedAcrossEpochsAndIncludesPendingMutations()
    {
        await using var database = await SqliteRepositoryTestDatabase.CreateAsync();
        var user = await AddUserAsync(database);
        var unaffected = await AddUserAsync(database);
        var row = Snapshot(user, UserSyncSnapshotStatus.IsolatedFork);
        await database.UserSyncSnapshots.AddAsync(row);
        Assert.IsTrue(await database.UserSyncSnapshots.HasIsolatedForkAsync(user.UId));
        Assert.IsFalse(await database.UserSyncSnapshots.HasIsolatedForkAsync(unaffected.UId));
        await database.UnitOfWork.FlushWritesAsync();
        using (var readback = database.OpenSession())
            Assert.IsTrue(await new UserSyncSnapshotRepository(readback).HasIsolatedForkAsync(user.UId));
        await using (var transaction = await database.UnitOfWork.BeginTransactionAsync())
        {
            row.Status = UserSyncSnapshotStatus.MergedReceipt;
            database.UserSyncSnapshots.Update(row);
            Assert.IsFalse(await database.UserSyncSnapshots.HasIsolatedForkAsync(user.UId));
            await transaction.RollbackAsync();
        }
        database.UnitOfWork.DiscardPendingWrites();
        Assert.IsTrue(await database.UserSyncSnapshots.HasIsolatedForkAsync(user.UId));
        row = (await database.UserSyncSnapshots.ListForUserAsync(user.UId)).Single();
        database.UserSyncSnapshots.Delete(row);
        Assert.IsFalse(await database.UserSyncSnapshots.HasIsolatedForkAsync(user.UId));
    }


    private static async Task<User> AddUserAsync(SqliteRepositoryTestDatabase baseline)
    {
        var user = new User { KeyEpoch = 2, MembershipEpoch = 3 };
        user.GenerateIntegrityHash();
        await baseline.Users.AddAsync(user);
        await baseline.UnitOfWork.FlushWritesAsync();
        return user;
    }


    private static UserSyncSnapshot Snapshot(User user, UserSyncSnapshotStatus status) => new()
    {
        UserId = user.UId,
        OriginDeviceId = Guid.NewGuid(),
        OriginInstanceId = Guid.NewGuid(),
        OriginRevision = 1,
        UserKeyEpoch = user.KeyEpoch,
        MembershipEpoch = user.MembershipEpoch,
        SnapshotHash = [0x10],
        EnvelopePayload = [0x20],
        Status = status
    };
}
