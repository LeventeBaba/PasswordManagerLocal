using NSec.Cryptography;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Repositories;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Services;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Persistence.AccountStorage;
using PasswordManagerLocal.Common.Backend.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Sync.ControlOperations;
using PasswordManagerLocal.Common.Tests.Fakes.Accounts;
using PasswordManagerLocal.Common.Tests.Fakes.Devices;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Runtime;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Security.Cryptography;


namespace PasswordManagerLocal.Common.Tests.TestInfrastructure;

internal sealed class RevocationReceiptScenario : IAsyncDisposable
{
    public required SqliteRepositoryTestDatabase Db { get; init; }
    public required Key[] Keys { get; init; }
    public required FakeDeviceIdentityService[] Peers { get; init; }
    public required UserMembershipAuthorization[] Members { get; init; }
    public required User User { get; init; }
    public required UserControlOperationEnvelope Operation { get; init; }
    public required byte[] DeletionPayload { get; init; }
    public UserLifecycleCoordinatorService Lifecycle { get; } = new();
    public RevocationReceiptService Receipts => ReceiptsFor(Db.UnitOfWork, Peers[1]);
    public UserMembershipAuthorizationService Membership => new(Db.UserMembershipAuthorizations, Db.UserOriginRemovalCutoffs, Peers[1]);
    public UserControlOperationInboxService Inbox => CreateInbox();

    public RevocationReceiptService ReceiptsFor(PasswordManagerLocal.Common.Backend.Persistence.SqliteSession session,
        FakeDeviceIdentityService identity) => new(new RevocationReceiptRepository(session),
            new UserMembershipAuthorizationRepository(session), new UserControlOperationRepository(session), identity, Lifecycle, session);


    public UserControlOperationInboxService CreateInbox(IUserAccountDeletionCleanupService? cleanup = null,
        PasswordManagerLocal.Common.Backend.Abstractions.Persistence.ICriticalControlIngressStore? ingress = null,
        IUserLifecycleCoordinator? lifecycle = null, IUserMembershipAuthorizationService? membership = null) => new(
        Db.UserControlOperations, Db.UserControlStates, Db.Users, Db.Devices, Db.UserDevices, Db.UserSyncSnapshots,
        lifecycle ?? Lifecycle, new FakeInteractiveSessionStateService(new FakeAuthService()), Db.UnitOfWork, membership ?? Membership,
        Db.UserMembershipAuthorizations, Peers[1], new FakeSyncRuntimeService(), Db.DeletedUserBarriers,
        cleanup ?? new UserAccountDeletionCleanupService(new UserAccountDeletionStore(Db.UnitOfWork, Db.Users, Db.DeviceEnrollmentCommits), Db.Users),
        revocationReceipts: Receipts, criticalIngress: ingress);


    public static async Task<RevocationReceiptScenario> CreateAsync(int peerCount = 3, bool authenticatedHistory = false,
        bool fileBacked = false)
    {
        var database = fileBacked
            ? await SqliteRepositoryTestDatabase.CreateFileBackedAsync()
            : await SqliteRepositoryTestDatabase.CreateAsync();
        var keys = Enumerable.Range(0, peerCount).Select(_ => Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters())).ToArray();
        var peers = keys.Select(key => new FakeDeviceIdentityService
        {
            LocalDeviceId = Guid.NewGuid(), OriginInstanceId = Guid.NewGuid(),
            SignPublicKey = key.PublicKey.Export(KeyBlobFormat.RawPublicKey), AgreementPublicKey = RandomNumberGenerator.GetBytes(32),
            FingerprintHex = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
            SignHandler = bytes => SignatureAlgorithm.Ed25519.Sign(key, bytes)
        }).ToArray();
        var user = new User
        {
            UId = Guid.NewGuid(), UsernameHash = RandomNumberGenerator.GetBytes(32), UsernameSalt = RandomNumberGenerator.GetBytes(32),
            PasswordSalt = [1], EncryptedPayload = [2], EncryptedGeneralUserDataPayload = [3],
            EncryptedUserPasswordsDataPayload = [4], EncryptedUserDevicesDataPayload = [5], SavedKey = RandomNumberGenerator.GetBytes(32),
            KeyEpoch = 1, MembershipEpoch = authenticatedHistory ? peerCount : 2, GeneralDataVersionPhysicalTimeUnixMilliseconds = 1000,
            GeneralDataVersionOriginDeviceId = peers[0].LocalDeviceId, GeneralDataVersionOriginInstanceId = peers[0].OriginInstanceId,
            LastModifiedAt = DateTimeOffset.UtcNow, UserDataLastModifiedAt = DateTimeOffset.UtcNow,
            GeneralUserDataLastModifiedAt = DateTimeOffset.UtcNow, UserPasswordsDataLastModifiedAt = DateTimeOffset.UtcNow,
            UserDevicesDataLastModifiedAt = DateTimeOffset.UtcNow
        };
        user.GenerateIntegrityHash();
        var members = peers.Select((peer, index) =>
        {
            var id = Guid.NewGuid();
            return new UserMembershipAuthorization
            {
                AuthorizationId = id, UserId = user.UId, DeviceId = peer.LocalDeviceId, OriginInstanceId = peer.OriginInstanceId,
                SignPublicKey = peer.SignPublicKey, SignPublicKeyHash = Hashing.SHA256Hash(peer.SignPublicKey),
                AgreementPublicKeyHash = Hashing.SHA256Hash(peer.AgreementPublicKey), TlsCertFingerprint = peer.FingerprintHex,
                DeviceType = peer.DeviceType, StartedMembershipEpoch = authenticatedHistory ? index + 1 : index == 0 ? 1 : 2, MinimumKeyEpoch = 1,
                IsActive = true, IsGenesis = index == 0, AdditionOperationId = index == 0 ? null : id,
                AdditionOperationHash = index == 0 ? null : RandomNumberGenerator.GetBytes(32)
            };
        }).ToArray();
        var historicalOperations = new List<UserControlOperationEnvelope>();
        if (authenticatedHistory)
        {
            for (var index = 1; index < peerCount; index++)
            {
                var peer = peers[index];
                var addition = new UserControlOperationEnvelope
                {
                    OperationId = members[index].AuthorizationId, UserId = user.UId, OperationType = UserControlOperationType.DeviceAddition,
                    OriginDeviceId = peers[0].LocalDeviceId, OriginInstanceId = peers[0].OriginInstanceId, OriginSequence = index,
                    PreviousKeyEpoch = 1, ResultingKeyEpoch = 1, PreviousMembershipEpoch = index, ResultingMembershipEpoch = index + 1,
                    CreatedAtUtc = DateTimeOffset.UtcNow,
                    OperationPayload = UserControlOperationEnvelopeUtil.SerializeDeviceAdditionPayload(
                        UserControlOperationEnvelopeUtil.CreateDeviceAdditionPayload(user.UId, 1, index, peer.LocalDeviceId,
                            peer.OriginInstanceId, peer.SignPublicKey, peer.AgreementPublicKey, peer.FingerprintHex, peer.DeviceType))
                };
                UserControlOperationEnvelopeUtil.FillOriginAuthentication(addition, peers[0]);
                members[index].AdditionOperationHash = addition.OperationHash.ToArray();
                historicalOperations.Add(addition);
                await database.UserControlOperations.AddAsync(UserControlOperationMapping.ToStoredOperation(addition,
                    UserControlOperationEnvelopeUtil.Serialize(addition), UserControlOperationStatus.Applied, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
            }
            foreach (var peer in peers)
            {
                var device = new Device { Id = peer.LocalDeviceId, SignPublicKey = peer.SignPublicKey, PublicKey = peer.AgreementPublicKey,
                    TlsCertFingerprint = peer.FingerprintHex, DeviceType = peer.DeviceType, IsTrusted = true };
                device.GenerateIntegrityHash();
                await database.Devices.AddAsync(device);
            }
        }
        await database.Users.AddAsync(user);
        foreach (var member in members) await database.UserMembershipAuthorizations.AddAsync(member);
        await database.UnitOfWork.FlushWritesAsync();
        var payload = UserControlOperationEnvelopeUtil.SerializeAccountDeletionPayload(
            UserControlOperationEnvelopeUtil.CreateAccountDeletionPayload(user, members));
        var operation = new UserControlOperationEnvelope
        {
            OperationId = Guid.NewGuid(), UserId = user.UId, OperationType = UserControlOperationType.AccountDeletion,
            OriginDeviceId = peers[0].LocalDeviceId, OriginInstanceId = peers[0].OriginInstanceId, OriginSequence = authenticatedHistory ? peerCount : 1,
            PreviousKeyEpoch = 1, ResultingKeyEpoch = 1, PreviousMembershipEpoch = user.MembershipEpoch, ResultingMembershipEpoch = user.MembershipEpoch,
            RevocationMembers = authenticatedHistory ? UserControlOperationEnvelopeUtil.CreateMembershipSummary(members) : [],
            RevocationHistoryProofs = historicalOperations,
            CreatedAtUtc = DateTimeOffset.UtcNow, OperationPayload = payload
        };
        UserControlOperationEnvelopeUtil.FillOriginAuthentication(operation, peers[0]);
        return new RevocationReceiptScenario { Db = database, Keys = keys, Peers = peers, Members = members, User = user, Operation = operation, DeletionPayload = payload };
    }


    public async ValueTask DisposeAsync()
    {
        foreach (var key in Keys) key.Dispose();
        await Db.DisposeAsync();
    }
}
