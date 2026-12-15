using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSec.Cryptography;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Constants;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Repositories;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Services;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Persistence;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Sync.ControlOperations;
using PasswordManagerLocal.Common.Tests.Fakes.Devices;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Delivery;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

[TestClass]
public sealed class UserControlInventorySqliteTests
{
    [TestMethod]
    public async Task BuildInventory_LoadsOnlyRelayableHistoryForEligibleUsers_AndKeepsOrderingAndFields()
    {
        await using var database = await SqliteRepositoryTestDatabase.CreateFileBackedAsync();
        using var key = Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters());
        var local = RecoveryTestMaterial.CreateIdentity(Id(10), Id(11), key);
        var secondInstallation = RecoveryTestMaterial.CreateIdentity(local.LocalDeviceId, Id(12), key);
        var otherAuthor = RecoveryTestMaterial.CreateIdentity(Id(20), Id(9), key);
        var peer = await AddPeerAsync(database);
        var historicalUserId = Id(1);
        var activeUserId = Id(2);
        var emptyActiveUserId = Id(3);
        var emptyHistoricalUserId = Id(4);
        await database.DeviceIdentity.Create(new LocalDeviceIdentity { Id = local.LocalDeviceId });
        await AddActiveRouteAsync(database, activeUserId, local.LocalDeviceId, peer.Id);
        await AddActiveRouteAsync(database, emptyActiveUserId, local.LocalDeviceId, peer.Id);

        var historical = HistoricalMembership(historicalUserId, peer);
        var wrongSigningKey = HistoricalMembership(Id(5), peer);
        wrongSigningKey.SignPublicKey = local.SignPublicKey;
        wrongSigningKey.SignPublicKeyHash = Hashing.SHA256Hash(local.SignPublicKey);
        var wrongFingerprint = HistoricalMembership(Id(6), peer);
        wrongFingerprint.TlsCertFingerprint = new string('B', 64);
        foreach (var member in new[] { historical, HistoricalMembership(activeUserId, peer),
                     HistoricalMembership(emptyHistoricalUserId, peer), wrongSigningKey, wrongFingerprint })
            await database.UserMembershipAuthorizations.AddAsync(member);

        var first = CreateAddition(activeUserId, local, sequence: 1, membershipEpoch: 1);
        var second = CreateAddition(activeUserId, local, sequence: 2, membershipEpoch: 2);
        var quarantined = CreateAddition(activeUserId, secondInstallation, sequence: 1, membershipEpoch: 3);
        quarantined.Status = UserControlOperationStatus.Quarantined;
        quarantined.ConflictingOperationHash = Hashing.SHA256Hash([0xA1]);
        var otherOrigin = CreateAddition(activeUserId, otherAuthor, sequence: 1, membershipEpoch: 4);
        var rejected = CreateAddition(activeUserId, local, sequence: 3, membershipEpoch: 5);
        rejected.Status = UserControlOperationStatus.Rejected;

        var predecessor = CreateAddition(historicalUserId, local, sequence: 1, membershipEpoch: 1);
        var newerKey = CreateAddition(historicalUserId, local, sequence: 2, membershipEpoch: 2, keyEpoch: 2);
        var removal = CreateRemoval(historical, local);
        var newerMembership = CreateAddition(historicalUserId, local, sequence: 4, membershipEpoch: 4);
        UserControlOperation[] eligibleHistory =
            [otherOrigin, second, quarantined, first, newerMembership, removal, newerKey, predecessor];
        foreach (var row in eligibleHistory)
            await database.UserControlOperations.AddAsync(row);
        await database.UserControlOperations.AddAsync(rejected);
        foreach (var unrelated in new[] { wrongSigningKey.UserId, wrongFingerprint.UserId, Id(7) })
            await database.UserControlOperations.AddAsync(CreateAddition(unrelated, local, sequence: 1, membershipEpoch: 1));
        await database.UnitOfWork.FlushWritesAsync();

        var service = CreateService(database, local);
        var (inventory, reads) = await SqliteReadMeasurement.CaptureAsync(() => service.BuildInventoryAsync(peer.Id));

        CollectionAssert.AreEqual(new[] { historicalUserId, activeUserId, emptyActiveUserId, emptyHistoricalUserId },
            inventory.Users.Select(user => Guid.Parse(user.UserId)).ToArray());
        CollectionAssert.AreEqual(new[] { EntryFor(predecessor), EntryFor(removal) }, inventory.Users[0].Operations.ToArray());
        CollectionAssert.AreEqual(new[] { EntryFor(first), EntryFor(second), EntryFor(quarantined), EntryFor(otherOrigin) },
            inventory.Users[1].Operations.ToArray());
        Assert.IsEmpty(inventory.Users[2].Operations);
        Assert.IsEmpty(inventory.Users[3].Operations);
        Assert.AreEqual(4L, reads.SqlReadCommands);
        Assert.AreEqual(eligibleHistory.Sum(row => (long)row.EnvelopePayload.Length), reads.EnvelopeBytesRead);
    }

    [TestMethod]
    public async Task BuildInventory_EnforcesUserLimitBeforeReadingControlHistory()
    {
        await using var database = await SqliteRepositoryTestDatabase.CreateFileBackedAsync();
        using var key = Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters());
        var local = RecoveryTestMaterial.CreateIdentity(Id(1), Id(2), key);
        var peer = await AddPeerAsync(database);
        for (var index = 1; index <= SyncConstants.MaxUserControlInventoryUsers + 1; index++)
            await database.UserMembershipAuthorizations.AddAsync(HistoricalMembership(Id(index), peer));
        await database.UserControlOperations.AddAsync(CreateAddition(Id(1), local, sequence: 1, membershipEpoch: 1));
        await database.UnitOfWork.FlushWritesAsync();

        var service = CreateService(database, local);
        var (failure, reads) = await SqliteReadMeasurement.CaptureAsync(() =>
            Assert.ThrowsExactlyAsync<InvalidOperationException>(() => service.BuildInventoryAsync(peer.Id)));

        Assert.AreEqual("The control-operation inventory user limit was reached.", failure.Message);
        Assert.AreEqual(3L, reads.SqlReadCommands);
        Assert.AreEqual(0L, reads.EnvelopeBytesRead);
    }

    [TestMethod]
    public async Task BuildInventory_UsesOneReadView_WhenRouteRevocationCommitsBeforeHistoryRead()
    {
        await using var database = await SqliteRepositoryTestDatabase.CreateFileBackedAsync();
        using var key = Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters());
        var local = RecoveryTestMaterial.CreateIdentity(Id(1), Id(2), key);
        var peer = await AddPeerAsync(database);
        var userId = Id(3);
        await database.DeviceIdentity.Create(new LocalDeviceIdentity { Id = local.LocalDeviceId });
        await AddActiveRouteAsync(database, userId, local.LocalDeviceId, peer.Id);
        var beforeRevocation = CreateAddition(userId, local, sequence: 1, membershipEpoch: 1);
        await database.UserControlOperations.AddAsync(beforeRevocation);
        await database.UnitOfWork.FlushWritesAsync();

        var afterRevocation = CreateAddition(userId, local, sequence: 2, membershipEpoch: 2);
        var routes = new ControlRouteReadHook(database.SyncRoutes, async () =>
        {
            using var writer = database.OpenSession();
            var links = new UserDeviceRepository(writer);
            var link = (await links.GetAsync(userId, peer.Id))!;
            link.IsSyncOn = false;
            links.Update(link);
            await new UserControlOperationRepository(writer).AddAsync(afterRevocation);
            await writer.FlushWritesAsync();
        });
        var inventory = await CreateService(database, local, routes).BuildInventoryAsync(peer.Id);

        Assert.AreEqual(userId.ToString("N"), inventory.Users.Single().UserId);
        CollectionAssert.AreEqual(new[] { EntryFor(beforeRevocation) }, inventory.Users.Single().Operations.ToArray());
        Assert.HasCount(2, await database.UserControlOperations.ListForUserAsync(userId));

        var service = CreateService(database, local);
        var (afterCommit, reads) = await SqliteReadMeasurement.CaptureAsync(() => service.BuildInventoryAsync(peer.Id));
        Assert.IsEmpty(afterCommit.Users);
        Assert.AreEqual(3L, reads.SqlReadCommands);
        Assert.AreEqual(0L, reads.EnvelopeBytesRead);
    }

    private static UserControlOperationAntiEntropyService CreateService(SqliteRepositoryTestDatabase database,
        FakeDeviceIdentityService local, ISyncRouteRepository? routes = null) =>
        new(database.UnitOfWork, database.UserControlOperations, database.Devices, routes ?? database.SyncRoutes,
            new FakeOutgoingDeltaBuilderService(), local, database.UserMembershipAuthorizations);

    private static async Task<Device> AddPeerAsync(SqliteRepositoryTestDatabase database)
    {
        var peer = new Device
        {
            PublicKey = new byte[32],
            SignPublicKey = Enumerable.Repeat((byte)0x55, 32).ToArray(),
            TlsCertFingerprint = new string('A', 64),
            IsTrusted = true,
            DeviceType = DeviceType.WindowsPc
        };
        await database.Devices.AddAsync(peer);
        return peer;
    }

    private static async Task AddActiveRouteAsync(SqliteRepositoryTestDatabase database, Guid userId, Guid localId, Guid peerId)
    {
        var user = new User { UId = userId, UsernameHash = Hashing.SHA256Hash(userId.ToByteArray()), KeyEpoch = 1, MembershipEpoch = 1 };
        user.GenerateIntegrityHash();
        await database.Users.AddAsync(user);
        await database.LocalUserDevices.AddAsync(new LocalUserDevice { UserId = userId, LocalDeviceIdentityId = localId, IsSyncOn = true });
        await database.UserDevices.AddAsync(new UserDevice { UserId = userId, DeviceId = peerId, IsSyncOn = true });
    }

    private static UserMembershipAuthorization HistoricalMembership(Guid userId, Device peer) => new()
    {
        AuthorizationId = Guid.NewGuid(),
        UserId = userId,
        DeviceId = peer.Id,
        OriginInstanceId = Guid.NewGuid(),
        SignPublicKey = peer.SignPublicKey,
        SignPublicKeyHash = peer.SignPublicKeyHash,
        AgreementPublicKeyHash = Hashing.SHA256Hash(peer.PublicKey),
        TlsCertFingerprint = peer.TlsCertFingerprint.ToLowerInvariant(),
        DeviceType = peer.DeviceType,
        IsGenesis = true,
        StartedMembershipEpoch = 1,
        EndedMembershipEpoch = 4,
        MinimumKeyEpoch = 1,
        MaximumKeyEpoch = 1
    };

    private static UserControlOperation CreateAddition(Guid userId, FakeDeviceIdentityService author, long sequence,
        long membershipEpoch, long keyEpoch = 1)
    {
        var addition = UserControlOperationEnvelopeUtil.CreateDeviceAdditionPayload(userId, keyEpoch, membershipEpoch,
            Guid.NewGuid(), Guid.NewGuid(), author.SignPublicKey, new byte[32], new string('C', 64), DeviceType.AndroidMobile);
        return CreateOperation(userId, author, UserControlOperationType.DeviceAddition, sequence, membershipEpoch, keyEpoch,
            UserControlOperationEnvelopeUtil.SerializeDeviceAdditionPayload(addition));
    }

    private static UserControlOperation CreateRemoval(UserMembershipAuthorization member, FakeDeviceIdentityService author)
    {
        var removal = new DeviceRemovalPayload
        {
            UserId = member.UserId,
            RemovedDeviceId = member.DeviceId,
            KeyEpoch = 1,
            PreviousMembershipEpoch = 3,
            ResultingMembershipEpoch = 4,
            Origins =
            [
                new DeviceRemovalOriginCutoffPayload
                {
                    AuthorizationId = member.AuthorizationId,
                    OriginInstanceId = member.OriginInstanceId,
                    UserKeyEpoch = 1,
                    SignPublicKeyHash = member.SignPublicKeyHash
                }
            ]
        };
        UserControlOperationEnvelopeUtil.FinalizeDeviceRemovalPayload(removal);
        return CreateOperation(member.UserId, author, UserControlOperationType.DeviceRemoval, 3,
            removal.PreviousMembershipEpoch, removal.KeyEpoch, UserControlOperationEnvelopeUtil.SerializeDeviceRemovalPayload(removal));
    }

    private static UserControlOperation CreateOperation(Guid userId, FakeDeviceIdentityService author, UserControlOperationType type,
        long sequence, long membershipEpoch, long keyEpoch, byte[] payload)
    {
        var envelope = new UserControlOperationEnvelope
        {
            OperationId = Guid.NewGuid(),
            UserId = userId,
            OperationType = type,
            OriginDeviceId = author.LocalDeviceId,
            OriginInstanceId = author.OriginInstanceId,
            OriginSequence = sequence,
            PreviousKeyEpoch = keyEpoch,
            ResultingKeyEpoch = keyEpoch,
            PreviousMembershipEpoch = membershipEpoch,
            ResultingMembershipEpoch = membershipEpoch + 1,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            OperationPayload = payload
        };
        UserControlOperationEnvelopeUtil.FillOriginAuthentication(envelope, author);
        return UserControlOperationMapping.ToStoredOperation(envelope, UserControlOperationEnvelopeUtil.Serialize(envelope),
            UserControlOperationStatus.Applied, envelope.CreatedAtUtc, envelope.CreatedAtUtc);
    }

    private static UserControlOperationInventoryEntry EntryFor(UserControlOperation row) => new()
    {
        OperationId = row.OperationId.ToString("N"),
        OriginDeviceId = row.OriginDeviceId.ToString("N"),
        OriginInstanceId = row.OriginInstanceId.ToString("N"),
        OriginSequence = row.OriginSequence,
        OperationType = (int)row.OperationType,
        PreviousKeyEpoch = row.PreviousKeyEpoch,
        ResultingKeyEpoch = row.ResultingKeyEpoch,
        PreviousMembershipEpoch = row.PreviousMembershipEpoch,
        ResultingMembershipEpoch = row.ResultingMembershipEpoch,
        OperationHash = ByteString.CopyFrom(row.OperationHash),
        Quarantined = row.Status == UserControlOperationStatus.Quarantined,
        ConflictingOperationHash = ByteString.CopyFrom(row.ConflictingOperationHash ?? [])
    };

    private static Guid Id(int value) => new(value, 0, 0, new byte[8]);

    private sealed class ControlRouteReadHook(ISyncRouteRepository inner, Func<Task> afterRead) : ISyncRouteRepository
    {
        public async Task<IReadOnlyList<Guid>> ListAllControlEligibleUserIdsAsync(Guid remoteDeviceId, CancellationToken ct = default)
        {
            var result = await inner.ListAllControlEligibleUserIdsAsync(remoteDeviceId, ct);
            await afterRead();
            return result;
        }

        public Task<bool> IsEligibleAsync(Guid userId, Guid remoteDeviceId, CancellationToken ct = default) =>
            inner.IsEligibleAsync(userId, remoteDeviceId, ct);
        public Task<bool> HasAnyEligibleAsync(IReadOnlyCollection<Guid> userIds, Guid remoteDeviceId, CancellationToken ct = default) =>
            inner.HasAnyEligibleAsync(userIds, remoteDeviceId, ct);
        public Task<IReadOnlyList<Guid>> ListEligibleUserIdsAsync(IReadOnlyCollection<Guid> userIds, Guid remoteDeviceId, CancellationToken ct = default) =>
            inner.ListEligibleUserIdsAsync(userIds, remoteDeviceId, ct);
        public Task<IReadOnlyList<Guid>> ListAllEligibleUserIdsAsync(Guid remoteDeviceId, CancellationToken ct = default) =>
            inner.ListAllEligibleUserIdsAsync(remoteDeviceId, ct);
        public Task<bool> HasEligibleUserForDeviceAsync(Guid deviceId, CancellationToken ct = default) =>
            inner.HasEligibleUserForDeviceAsync(deviceId, ct);
    }
}
