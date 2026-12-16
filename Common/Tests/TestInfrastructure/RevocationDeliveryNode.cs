using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Services;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Sync.ControlOperations;
using PasswordManagerLocal.Common.Tests.Fakes.Accounts;
using PasswordManagerLocal.Common.Tests.Fakes.Devices;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Runtime;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;


namespace PasswordManagerLocal.Common.Tests.TestInfrastructure;

internal sealed class RevocationDeliveryNode : IAsyncDisposable
{
    private readonly bool _owns;
    private readonly UserLifecycleCoordinatorService _lifecycle = new();
    public SqliteRepositoryTestDatabase Db { get; }
    public FakeDeviceIdentityService Identity { get; }
    public RevocationReceiptService Receipts { get; }
    public RevocationDeliveryService Delivery { get; }
    public UserControlOperationInboxService Inbox { get; }
    public UserControlOperationWriterService Writer { get; }
    private RevocationDeliveryNode(SqliteRepositoryTestDatabase database, FakeDeviceIdentityService identity, bool owns)
    {
        Db = database; Identity = identity; _owns = owns;
        var membership = new UserMembershipAuthorizationService(Db.UserMembershipAuthorizations, Db.UserOriginRemovalCutoffs, identity);
        Receipts = new(Db.RevocationReceipts, Db.UserMembershipAuthorizations, Db.UserControlOperations, identity, _lifecycle, Db.UnitOfWork, Db.Devices);
        Delivery = new(Db.RevocationReceipts, Db.UserControlOperations, Db.UserControlStates, Db.DeletedUserBarriers, Db.UserMembershipAuthorizations);
        Inbox = new(Db.UserControlOperations, Db.UserControlStates, Db.Users, Db.Devices, Db.UserDevices, Db.UserSyncSnapshots,
            _lifecycle, new FakeInteractiveSessionStateService(new FakeAuthService()), Db.UnitOfWork, membership,
            Db.UserMembershipAuthorizations, identity, new FakeSyncRuntimeService(), Db.DeletedUserBarriers,
            new UserAccountDeletionCleanupService(new PasswordManagerLocal.Common.Backend.Persistence.AccountStorage.UserAccountDeletionStore(Db.UnitOfWork, Db.Users, Db.DeviceEnrollmentCommits), Db.Users),
            revocationReceipts: Receipts);
        Writer = new(Db.UserControlOperations, Db.UserControlStates, Db.Users, Db.Devices, Db.UserDevices,
            Db.UserMembershipAuthorizations, membership, identity, _lifecycle, Db.UnitOfWork, revocationReceipts: Receipts);
    }




    public static RevocationDeliveryNode Wrap(RevocationReceiptScenario scenario) => new(scenario.Db, scenario.Peers[1], false);


    public static async Task<RevocationDeliveryNode> CreateAsync(RevocationReceiptScenario scenario, int index)
    {
        var db = await SqliteRepositoryTestDatabase.CreateAsync();
        await db.Users.AddAsync(scenario.User);
        foreach (var member in scenario.Members) await db.UserMembershipAuthorizations.AddAsync(member);
        foreach (var peer in scenario.Peers)
        {
            var device = new Device { Id = peer.LocalDeviceId, SignPublicKey = peer.SignPublicKey, PublicKey = peer.AgreementPublicKey,
                TlsCertFingerprint = peer.FingerprintHex, DeviceType = peer.DeviceType, IsTrusted = true };
            device.GenerateIntegrityHash(); await db.Devices.AddAsync(device);
        }
        foreach (var operation in scenario.Operation.RevocationHistoryProofs)
            await db.UserControlOperations.AddAsync(UserControlOperationMapping.ToStoredOperation(operation,
                UserControlOperationEnvelopeUtil.Serialize(operation), UserControlOperationStatus.Applied, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        await db.UserControlStates.AddAsync(new UserControlState { UserId = scenario.User.UId, LocalOriginInstanceId = scenario.Peers[index].OriginInstanceId,
            NextOriginSequence = index == 0 ? scenario.Peers.Length + 1 : 1, AppliedKeyEpoch = 1, AppliedMembershipEpoch = scenario.User.MembershipEpoch });
        await db.UnitOfWork.FlushWritesAsync();
        return new(db, scenario.Peers[index], true);
    }


    public Task<UserControlOperationReceiptResult> ApplyAsync(UserControlOperationEnvelope operation) => Inbox.StoreAndApplyAsync(operation, Guid.NewGuid());


    public async Task<UserControlOperationEnvelope> CreateDeletionAsync(User user)
    {
        await using var transaction = await Db.UnitOfWork.BeginTransactionAsync();
        var operation = await Writer.CreateAppliedAccountDeletionUnderLifecycleAsync(user);
        var payload = UserControlOperationEnvelopeUtil.DeserializeAccountDeletionPayload(operation.OperationPayload);
        await Db.DeletedUserBarriers.AddAsync(DeletedUserBarrierUtil.Create(operation, payload, DateTimeOffset.UtcNow));
        await new UserAccountDeletionCleanupService(new PasswordManagerLocal.Common.Backend.Persistence.AccountStorage.UserAccountDeletionStore(Db.UnitOfWork, Db.Users, Db.DeviceEnrollmentCommits), Db.Users)
            .DeleteCanonicalAndPendingStateAsync(user.UId);
        await Receipts.StageAppliedAsync(operation); await Db.UnitOfWork.FlushWritesAsync(); await transaction.CommitAsync();
        return operation;
    }


    public async ValueTask DisposeAsync() { if (_owns) await Db.DisposeAsync(); }
}
