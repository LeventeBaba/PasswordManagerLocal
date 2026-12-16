using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSec.Cryptography;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Repositories;
using PasswordManagerLocal.Common.Backend.Services;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Persistence;
using PasswordManagerLocal.Common.Backend.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Sync.ControlOperations;
using PasswordManagerLocal.Common.Tests.Fakes.Accounts;
using PasswordManagerLocal.Common.Tests.Fakes.Devices;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Control;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Delivery;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Runtime;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

using MSTestAssert = Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

[TestClass]
public sealed class UserControlOperationServiceTests
{
    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    [TestCategory("Security")]
    public async Task KeyEpochOperation_LockedReceiverAppliesAndDuplicateIsIdempotent()
    {
        await using var database = await SqliteRepositoryTestDatabase.CreateAsync();
        using var signingKey = Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters());
        var author = CreateIdentity(signingKey);
        var canonical = CreateUser(keyEpoch: 1, marker: 0x10, savedKey: [0xAA, 0xBB]);
        var authorDevice = CreateTrustedDevice(author.LocalDeviceId, author.SignPublicKey);
        var link = new UserDevice
        {
            UserId = canonical.UId,
            DeviceId = authorDevice.Id,
            IsSyncOn = true,
            IsDeleted = false
        };
        link.GenerateIntegrityHash();

        await database.Users.AddAsync(canonical);
        await database.Devices.AddAsync(authorDevice);
        await database.UserDevices.AddAsync(link);
        await database.UnitOfWork.FlushWritesAsync();
        var lifecycle = new UserLifecycleCoordinatorService();
        var membership = new FakeUserMembershipAuthorizationService();
        var loginIdentities = new UserLoginIdentityProjectionService(
            database.Users,
            database.UserSyncSnapshots,
            membership,
            lifecycle,
            database.UnitOfWork,
            database.DeletedUserBarriers);
        await loginIdentities.SetCanonicalAsync(canonical, canonical.GetGeneralUserDataVersion());
        await database.UnitOfWork.FlushWritesAsync();

        var replacement = CreateReplacement(canonical, marker: 0x40);
        var envelope = CreateSignedKeyReplacement(replacement, author, originSequence: 1);
        var auth = new FakeAuthService();
        var service = new UserControlOperationInboxService(
            database.UserControlOperations,
            database.UserControlStates,
            database.Users,
            database.Devices,
            database.UserDevices,
            database.UserSyncSnapshots,
            lifecycle,
            new FakeInteractiveSessionStateService(auth),
            database.UnitOfWork,
            membership,
            database.UserMembershipAuthorizations,
            new FakeDeviceIdentityService(),
            new FakeSyncRuntimeService(),
            loginIdentities: loginIdentities);

        var first = await service.StoreAndApplyAsync(envelope, authorDevice.Id);
        var duplicate = await service.StoreAndApplyAsync(envelope, authorDevice.Id);

        var reloaded = await database.Users.GetByIdAsync(canonical.UId)
            ?? throw new AssertFailedException("The canonical user is missing.");
        var stored = await database.UserControlOperations.GetByIdAsync(envelope.OperationId)
            ?? throw new AssertFailedException("The stored control operation is missing.");
        var loginIdentity = await database.Users.GetLoginIdentityStateAsync(canonical.UId);

        MSTestAssert.AreEqual(UserControlOperationReceiptState.Applied, first.State);
        MSTestAssert.AreEqual(UserControlOperationReceiptState.Applied, duplicate.State);
        MSTestAssert.AreEqual(2L, reloaded.KeyEpoch);
        MSTestAssert.AreEqual(replacement.MembershipEpoch, reloaded.MembershipEpoch);
        MSTestAssert.IsNull(reloaded.SavedKey);
        CollectionAssert.AreEqual(replacement.EncryptedPayload, reloaded.EncryptedPayload);
        CollectionAssert.AreEqual(replacement.IntegrityHash, reloaded.IntegrityHash);
        MSTestAssert.AreEqual(UserControlOperationStatus.Applied, stored.Status);
        MSTestAssert.IsNotNull(loginIdentity);
        MSTestAssert.AreEqual(replacement.KeyEpoch, loginIdentity!.KeyEpoch);
        MSTestAssert.AreEqual(replacement.GetGeneralUserDataVersion(), loginIdentity.Version);
        CollectionAssert.AreEqual(replacement.UsernameHash, loginIdentity.UsernameHash);
        CollectionAssert.AreEqual(replacement.UsernameSalt, loginIdentity.UsernameSalt);
        MSTestAssert.HasCount(1, auth.LogoutUserCalls);
        MSTestAssert.AreEqual(AuthSessionInvalidationReason.ProfilePasswordChanged, auth.LogoutUserCalls[0].Reason);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    [TestCategory("Security")]
    public async Task SameOperationIdWithDifferentHash_DurablyQuarantinesControlPlane()
    {
        await using var database = await SqliteRepositoryTestDatabase.CreateAsync();
        using var signingKey = Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters());
        var author = CreateIdentity(signingKey);
        var canonical = CreateUser(keyEpoch: 1, marker: 0x10);
        var authorDevice = CreateTrustedDevice(author.LocalDeviceId, author.SignPublicKey);
        var link = new UserDevice { UserId = canonical.UId, DeviceId = authorDevice.Id, IsSyncOn = true };
        link.GenerateIntegrityHash();
        await database.Users.AddAsync(canonical);
        await database.Devices.AddAsync(authorDevice);
        await database.UserDevices.AddAsync(link);
        await database.UnitOfWork.FlushWritesAsync();

        var firstReplacement = CreateReplacement(canonical, marker: 0x40);
        var first = CreateSignedKeyReplacement(firstReplacement, author, originSequence: 1);
        var service = new UserControlOperationInboxService(
            database.UserControlOperations,
            database.UserControlStates,
            database.Users,
            database.Devices,
            database.UserDevices,
            database.UserSyncSnapshots,
            new UserLifecycleCoordinatorService(),
            new FakeInteractiveSessionStateService(new FakeAuthService()),
            database.UnitOfWork,
            new FakeUserMembershipAuthorizationService(),
            database.UserMembershipAuthorizations,
            new FakeDeviceIdentityService(),
            new FakeSyncRuntimeService());
        await service.StoreAndApplyAsync(first, authorDevice.Id);

        var conflictingReplacement = CreateUser(keyEpoch: 2, marker: 0x70);
        conflictingReplacement.UId = canonical.UId;
        conflictingReplacement.GenerateIntegrityHash();
        var conflicting = CreateSignedKeyReplacement(conflictingReplacement, author, originSequence: 2);
        conflicting.OperationId = first.OperationId;
        UserControlOperationEnvelopeUtil.FillOriginAuthentication(conflicting, author);

        var receipt = await service.StoreAndApplyAsync(conflicting, authorDevice.Id);

        var row = await database.UserControlOperations.GetByIdAsync(first.OperationId)
            ?? throw new AssertFailedException("The stored control operation is missing.");
        var state = await database.UserControlStates.GetAsync(canonical.UId)
            ?? throw new AssertFailedException("The control state is missing.");
        MSTestAssert.AreEqual(UserControlOperationReceiptState.Quarantined, receipt.State);
        MSTestAssert.AreEqual(UserControlOperationStatus.Quarantined, row.Status);
        MSTestAssert.IsTrue(state.HasConflict);
        CollectionAssert.AreEqual(conflicting.OperationHash, row.ConflictingOperationHash);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    [TestCategory("Security")]
    public async Task DifferentAuthorsClaimingSameBaseTransition_QuarantinesBothExactOperations()
    {
        await using var database = await SqliteRepositoryTestDatabase.CreateAsync();
        using var firstSigningKey = Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters());
        using var secondSigningKey = Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters());
        var firstAuthor = CreateIdentity(firstSigningKey);
        var secondAuthor = CreateIdentity(secondSigningKey);
        var canonical = CreateUser(keyEpoch: 1, marker: 0x10);
        var firstDevice = CreateTrustedDevice(firstAuthor.LocalDeviceId, firstAuthor.SignPublicKey);
        var secondDevice = CreateTrustedDevice(secondAuthor.LocalDeviceId, secondAuthor.SignPublicKey);
        var firstLink = new UserDevice { UserId = canonical.UId, DeviceId = firstDevice.Id, IsSyncOn = true };
        var secondLink = new UserDevice { UserId = canonical.UId, DeviceId = secondDevice.Id, IsSyncOn = true };
        firstLink.GenerateIntegrityHash();
        secondLink.GenerateIntegrityHash();
        await database.Users.AddAsync(canonical);
        await database.Devices.AddAsync(firstDevice);
        await database.Devices.AddAsync(secondDevice);
        await database.UserDevices.AddAsync(firstLink);
        await database.UserDevices.AddAsync(secondLink);
        await database.UnitOfWork.FlushWritesAsync();

        var firstReplacement = CreateReplacement(canonical, marker: 0x41);
        var secondReplacement = CreateReplacement(canonical, marker: 0x71);
        var first = CreateSignedKeyReplacement(firstReplacement, firstAuthor, originSequence: 1);
        var second = CreateSignedKeyReplacement(secondReplacement, secondAuthor, originSequence: 1);
        var service = new UserControlOperationInboxService(
            database.UserControlOperations,
            database.UserControlStates,
            database.Users,
            database.Devices,
            database.UserDevices,
            database.UserSyncSnapshots,
            new UserLifecycleCoordinatorService(),
            new FakeInteractiveSessionStateService(new FakeAuthService()),
            database.UnitOfWork,
            new FakeUserMembershipAuthorizationService(),
            database.UserMembershipAuthorizations,
            new FakeDeviceIdentityService(),
            new FakeSyncRuntimeService());

        MSTestAssert.AreEqual(
            UserControlOperationReceiptState.Applied,
            (await service.StoreAndApplyAsync(first, firstDevice.Id)).State);
        var conflictingReceipt = await service.StoreAndApplyAsync(second, secondDevice.Id);

        var rows = await database.UserControlOperations.ListForUserAsync(canonical.UId);
        var state = await database.UserControlStates.GetAsync(canonical.UId)
            ?? throw new AssertFailedException("The control state is missing.");

        MSTestAssert.AreEqual(UserControlOperationReceiptState.Quarantined, conflictingReceipt.State);
        MSTestAssert.HasCount(2, rows);
        MSTestAssert.IsTrue(rows.All(operation => operation.Status == UserControlOperationStatus.Quarantined));
        MSTestAssert.IsTrue(state.HasConflict);
        CollectionAssert.AreEquivalent(
            new[] { first.OperationId, second.OperationId },
            rows.Select(operation => operation.OperationId).ToArray());
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task StoredPendingOperation_CanBeAppliedAfterRestartWhenPrecedingEpochArrives()
    {
        await using var database = await SqliteRepositoryTestDatabase.CreateAsync();
        using var signingKey = Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters());
        var author = CreateIdentity(signingKey);
        var canonical = CreateUser(keyEpoch: 1, marker: 0x10);
        var authorDevice = CreateTrustedDevice(author.LocalDeviceId, author.SignPublicKey);
        var link = new UserDevice { UserId = canonical.UId, DeviceId = authorDevice.Id, IsSyncOn = true };
        link.GenerateIntegrityHash();
        await database.Users.AddAsync(canonical);
        await database.Devices.AddAsync(authorDevice);
        await database.UserDevices.AddAsync(link);
        await database.UnitOfWork.FlushWritesAsync();

        var epochTwo = CreateReplacement(canonical, marker: 0x20);
        var epochThree = CreateReplacement(epochTwo, marker: 0x30);
        var envelope = CreateSignedKeyReplacement(epochThree, author, originSequence: 2);
        var firstService = new UserControlOperationInboxService(
            database.UserControlOperations,
            database.UserControlStates,
            database.Users,
            database.Devices,
            database.UserDevices,
            database.UserSyncSnapshots,
            new UserLifecycleCoordinatorService(),
            new FakeInteractiveSessionStateService(new FakeAuthService()),
            database.UnitOfWork,
            new FakeUserMembershipAuthorizationService(),
            database.UserMembershipAuthorizations,
            new FakeDeviceIdentityService(),
            new FakeSyncRuntimeService());

        var stored = await firstService.StoreAndApplyAsync(envelope, authorDevice.Id);
        MSTestAssert.AreEqual(UserControlOperationReceiptState.StoredPending, stored.State);

        UserControlOperationEnvelopeUtil.ApplyKeyEpochReplacementPayload(
            UserControlOperationEnvelopeUtil.CreateKeyEpochReplacementPayload(epochTwo, previousKeyEpoch: 1),
            canonical);
        database.Users.Update(canonical);
        await database.UnitOfWork.FlushWritesAsync();

        using var restartedSession = database.OpenSession();
        var restartedService = new UserControlOperationInboxService(
            new UserControlOperationRepository(restartedSession),
            new UserControlStateRepository(restartedSession),
            new UserRepository(restartedSession),
            new DeviceRepository(restartedSession),
            new UserDeviceRepository(restartedSession),
            new UserSyncSnapshotRepository(restartedSession),
            new UserLifecycleCoordinatorService(),
            new FakeInteractiveSessionStateService(new FakeAuthService()),
            restartedSession,
            new FakeUserMembershipAuthorizationService(),
            new UserMembershipAuthorizationRepository(restartedSession),
            new FakeDeviceIdentityService(),
            new FakeSyncRuntimeService());
        var applied = await restartedService.TryApplyStoredAsync(envelope.OperationId);

        var reloaded = await database.Users.GetByIdAsync(canonical.UId)
            ?? throw new AssertFailedException("The canonical user is missing.");
        MSTestAssert.AreEqual(UserControlOperationReceiptState.Applied, applied.State);
        MSTestAssert.AreEqual(3L, reloaded.KeyEpoch);
        CollectionAssert.AreEqual(epochThree.EncryptedPayload, reloaded.EncryptedPayload);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    [TestCategory("Security")]
    public async Task ResultingEpochAlreadyPresentWithDifferentCanonicalState_QuarantinesInsteadOfClaimingIdempotence()
    {
        await using var database = await SqliteRepositoryTestDatabase.CreateAsync();
        using var signingKey = Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters());
        var author = CreateIdentity(signingKey);
        var canonical = CreateUser(keyEpoch: 2, marker: 0x22);
        var authorDevice = CreateTrustedDevice(author.LocalDeviceId, author.SignPublicKey);
        var link = new UserDevice { UserId = canonical.UId, DeviceId = authorDevice.Id, IsSyncOn = true };
        link.GenerateIntegrityHash();
        await database.Users.AddAsync(canonical);
        await database.Devices.AddAsync(authorDevice);
        await database.UserDevices.AddAsync(link);
        await database.UnitOfWork.FlushWritesAsync();

        var differentReplacement = CreateUser(keyEpoch: 2, marker: 0x77);
        differentReplacement.UId = canonical.UId;
        differentReplacement.GenerateIntegrityHash();
        var envelope = CreateSignedKeyReplacement(differentReplacement, author, originSequence: 1);
        var auth = new FakeAuthService();
        var service = new UserControlOperationInboxService(
            database.UserControlOperations,
            database.UserControlStates,
            database.Users,
            database.Devices,
            database.UserDevices,
            database.UserSyncSnapshots,
            new UserLifecycleCoordinatorService(),
            new FakeInteractiveSessionStateService(auth),
            database.UnitOfWork,
            new FakeUserMembershipAuthorizationService(),
            database.UserMembershipAuthorizations,
            new FakeDeviceIdentityService(),
            new FakeSyncRuntimeService());

        var receipt = await service.StoreAndApplyAsync(envelope, authorDevice.Id);

        var reloaded = await database.Users.GetByIdAsync(canonical.UId)
            ?? throw new AssertFailedException("The canonical user is missing.");
        var row = await database.UserControlOperations.GetByIdAsync(envelope.OperationId)
            ?? throw new AssertFailedException("The stored control operation is missing.");
        var state = await database.UserControlStates.GetAsync(canonical.UId)
            ?? throw new AssertFailedException("The control state is missing.");
        MSTestAssert.AreEqual(UserControlOperationReceiptState.Quarantined, receipt.State);
        MSTestAssert.AreEqual(UserControlOperationStatus.Quarantined, row.Status);
        MSTestAssert.IsTrue(state.HasConflict);
        CollectionAssert.AreEqual(canonical.EncryptedPayload, reloaded.EncryptedPayload);
        MSTestAssert.IsEmpty(auth.LogoutUserCalls);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task RelayedDeviceAddition_ReactivatesRelayPeerAndPreservesExistingLastSeen(bool deviceAlreadyKnown)
    {
        await using var database = await SqliteRepositoryTestDatabase.CreateAsync();
        using var authorSigningKey = Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters());
        var author = CreateIdentity(authorSigningKey);
        var canonical = CreateUser(keyEpoch: 1, marker: 0x31);
        var relayDeviceId = Guid.NewGuid();
        var relayDevice = CreateTrustedDevice(relayDeviceId, Enumerable.Repeat((byte)0x52, 32).ToArray());
        var relayLink = new UserDevice
        {
            UserId = canonical.UId,
            DeviceId = relayDeviceId,
            IsSyncOn = true,
            IsDeleted = false
        };
        relayLink.GenerateIntegrityHash();

        await database.Users.AddAsync(canonical);
        await database.Devices.AddAsync(relayDevice);
        await database.UserDevices.AddAsync(relayLink);
        await database.UnitOfWork.FlushWritesAsync();

        var newDeviceId = Guid.NewGuid();
        var knownDevice = CreateTrustedDevice(newDeviceId, Enumerable.Repeat((byte)0x74, 32).ToArray());
        var previousLastSeen = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        knownDevice.LastSeen = previousLastSeen;
        if (deviceAlreadyKnown)
        {
            knownDevice.GenerateIntegrityHash();
            await database.Devices.AddAsync(knownDevice);
            await database.UnitOfWork.FlushWritesAsync();
        }

        var payload = UserControlOperationEnvelopeUtil.CreateDeviceAdditionPayload(
            canonical.UId,
            canonical.KeyEpoch,
            canonical.MembershipEpoch,
            newDeviceId,
            Guid.NewGuid(),
            knownDevice.PublicKey,
            knownDevice.SignPublicKey,
            knownDevice.TlsCertFingerprint,
            knownDevice.DeviceType);
        var envelope = new UserControlOperationEnvelope
        {
            OperationId = Guid.NewGuid(),
            UserId = canonical.UId,
            OperationType = UserControlOperationType.DeviceAddition,
            OriginDeviceId = author.LocalDeviceId,
            OriginInstanceId = author.OriginInstanceId,
            OriginSequence = 1,
            PreviousKeyEpoch = canonical.KeyEpoch,
            ResultingKeyEpoch = canonical.KeyEpoch,
            PreviousMembershipEpoch = canonical.MembershipEpoch,
            ResultingMembershipEpoch = canonical.MembershipEpoch + 1,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            OperationPayload = UserControlOperationEnvelopeUtil.SerializeDeviceAdditionPayload(payload)
        };
        UserControlOperationEnvelopeUtil.FillOriginAuthentication(envelope, author);

        var activation = new FakeSyncQueueService();
        var localIdentity = new FakeDeviceIdentityService { LocalDeviceId = Guid.NewGuid() };
        var service = new UserControlOperationInboxService(
            database.UserControlOperations,
            database.UserControlStates,
            database.Users,
            database.Devices,
            database.UserDevices,
            database.UserSyncSnapshots,
            new UserLifecycleCoordinatorService(),
            new FakeInteractiveSessionStateService(new FakeAuthService()),
            database.UnitOfWork,
            new FakeUserMembershipAuthorizationService(),
            database.UserMembershipAuthorizations,
            localIdentity,
            new FakeSyncRuntimeService(),
            pendingSyncActivation: activation);

        var receipt = await service.StoreAndApplyAsync(envelope, relayDeviceId);

        MSTestAssert.AreEqual(UserControlOperationReceiptState.Applied, receipt.State);
        var updatedDevice = await database.Devices.GetDetachedByIdAsync(newDeviceId);
        MSTestAssert.IsNotNull(updatedDevice);
        if (deviceAlreadyKnown)
            MSTestAssert.AreEqual(previousLastSeen, updatedDevice.LastSeen);
        CollectionAssert.AreEquivalent(
            new[] { newDeviceId, relayDeviceId },
            activation.ActivatedDevices.Select(device => device.Id).Distinct().ToArray());
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task AppliedOperation_PersistsAfterCanonicalUserDeletion()
    {
        await using var database = await SqliteRepositoryTestDatabase.CreateAsync();
        using var signingKey = Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters());
        var identity = CreateIdentity(signingKey);
        var user = CreateUser(keyEpoch: 2, marker: 0x50);
        var authorization = CreateActiveAuthorization(user.UId, identity, minimumKeyEpoch: 1);
        await database.Users.AddAsync(user);
        await database.UserMembershipAuthorizations.AddAsync(authorization);
        await database.UnitOfWork.FlushWritesAsync();

        var writer = new UserControlOperationWriterService(
            database.UserControlOperations,
            database.UserControlStates,
            database.Users,
            database.Devices,
            database.UserDevices,
            database.UserMembershipAuthorizations,
            new FakeUserMembershipAuthorizationService(),
            identity,
            new UserLifecycleCoordinatorService(),
            database.UnitOfWork);
        var envelope = await writer.CreateAppliedKeyEpochReplacementAsync(user, previousKeyEpoch: 1);

        database.Users.Delete(user);
        await database.UnitOfWork.FlushWritesAsync();

        MSTestAssert.IsFalse(await database.Users.ExistsAsync(user.UId));
        var retained = await database.UserControlOperations.GetByIdAsync(envelope.OperationId)
            ?? throw new AssertFailedException("The stored control operation is missing.");
        MSTestAssert.AreEqual(UserControlOperationStatus.Applied, retained.Status);
        CollectionAssert.AreEqual(envelope.OperationHash, retained.OperationHash);
    }


    private static FakeDeviceIdentityService CreateIdentity(Key signingKey)
    {
        var deviceId = Guid.NewGuid();
        return new FakeDeviceIdentityService
        {
            LocalDeviceId = deviceId,
            OriginInstanceId = Guid.NewGuid(),
            AgreementPublicKey = Enumerable.Repeat((byte)0x33, 32).ToArray(),
            SignPublicKey = signingKey.PublicKey.Export(KeyBlobFormat.RawPublicKey),
            FingerprintHex = Convert.ToHexString(deviceId.ToByteArray().Concat(deviceId.ToByteArray()).ToArray()),
            SignHandler = bytes => SignatureAlgorithm.Ed25519.Sign(signingKey, bytes)
        };
    }


    private static UserMembershipAuthorization CreateActiveAuthorization(Guid userId, FakeDeviceIdentityService identity, long minimumKeyEpoch) =>
        new()
        {
            UserId = userId,
            DeviceId = identity.LocalDeviceId,
            OriginInstanceId = identity.OriginInstanceId,
            SignPublicKey = identity.SignPublicKey.ToArray(),
            SignPublicKeyHash = PasswordManagerLocal.Common.Backend.Security.Hashing.SHA256Hash(identity.SignPublicKey),
            AgreementPublicKeyHash = PasswordManagerLocal.Common.Backend.Security.Hashing.SHA256Hash(identity.AgreementPublicKey),
            TlsCertFingerprint = identity.FingerprintHex,
            DeviceType = identity.DeviceType,
            StartedMembershipEpoch = 1,
            MinimumKeyEpoch = minimumKeyEpoch,
            IsActive = true,
            IsGenesis = true
        };


    private static Device CreateTrustedDevice(Guid id, byte[] signPublicKey)
    {
        var device = new Device
        {
            Id = id,
            PublicKey = Enumerable.Repeat((byte)0x22, 32).ToArray(),
            SignPublicKey = signPublicKey.ToArray(),
            TlsCertFingerprint = Convert.ToHexString(id.ToByteArray().Concat(id.ToByteArray()).ToArray()),
            DeviceType = DeviceType.WindowsPc,
            IsTrusted = true,
            IsBlocked = false
        };
        device.GenerateIntegrityHash();
        return device;
    }


    private static User CreateUser(long keyEpoch, byte marker, byte[]? savedKey = null)
    {
        var now = DateTimeOffset.UtcNow;
        var user = new User
        {
            UId = Guid.NewGuid(),
            UsernameHash = Enumerable.Repeat(marker, 32).ToArray(),
            UsernameSalt = Enumerable.Repeat((byte)(marker ^ 0x5A), 32).ToArray(),
            PasswordSalt = [marker, 0x03],
            EncryptedPayload = [marker, 0x10],
            EncryptedGeneralUserDataPayload = [marker, 0x20],
            EncryptedUserPasswordsDataPayload = [marker, 0x30],
            EncryptedUserDevicesDataPayload = [marker, 0x40],
            SavedKey = savedKey,
            KeyEpoch = keyEpoch,
            MembershipEpoch = 1,
            GeneralDataVersionPhysicalTimeUnixMilliseconds = 1_000,
            GeneralDataVersionLogicalCounter = 0,
            GeneralDataVersionOriginDeviceId = Guid.Parse("B05F46DB-0F20-4B63-AF2E-9E88F231C57C"),
            GeneralDataVersionOriginInstanceId = Guid.Parse("54C33A5E-5091-4BB1-9517-FDA006123088"),
            LastModifiedAt = now,
            UserDataLastModifiedAt = now,
            GeneralUserDataLastModifiedAt = now,
            UserPasswordsDataLastModifiedAt = now,
            UserDevicesDataLastModifiedAt = now
        };
        user.GenerateIntegrityHash();
        return user;
    }


    private static User CreateReplacement(User canonical, byte marker)
    {
        var now = DateTimeOffset.UtcNow.AddSeconds(1);
        var replacement = new User
        {
            UId = canonical.UId,
            UsernameHash = canonical.UsernameHash.ToArray(),
            UsernameSalt = canonical.UsernameSalt.ToArray(),
            PasswordSalt = [marker, 0x03],
            EncryptedPayload = [marker, 0x10],
            EncryptedGeneralUserDataPayload = [marker, 0x20],
            EncryptedUserPasswordsDataPayload = [marker, 0x30],
            EncryptedUserDevicesDataPayload = [marker, 0x40],
            KeyEpoch = canonical.KeyEpoch + 1,
            MembershipEpoch = canonical.MembershipEpoch,
            GeneralDataVersionPhysicalTimeUnixMilliseconds = canonical.GeneralDataVersionPhysicalTimeUnixMilliseconds,
            GeneralDataVersionLogicalCounter = canonical.GeneralDataVersionLogicalCounter,
            GeneralDataVersionOriginDeviceId = canonical.GeneralDataVersionOriginDeviceId,
            GeneralDataVersionOriginInstanceId = canonical.GeneralDataVersionOriginInstanceId,
            LastModifiedAt = now,
            UserDataLastModifiedAt = now,
            GeneralUserDataLastModifiedAt = now,
            UserPasswordsDataLastModifiedAt = now,
            UserDevicesDataLastModifiedAt = now
        };
        replacement.GenerateIntegrityHash();
        return replacement;
    }


    private static UserControlOperationEnvelope CreateSignedKeyReplacement(
        User replacement,
        FakeDeviceIdentityService identity,
        long originSequence)
    {
        var previousKeyEpoch = replacement.KeyEpoch - 1;
        var payload = UserControlOperationEnvelopeUtil.CreateKeyEpochReplacementPayload(replacement, previousKeyEpoch);
        var envelope = new UserControlOperationEnvelope
        {
            OperationId = Guid.NewGuid(),
            UserId = replacement.UId,
            OperationType = UserControlOperationType.KeyEpochReplacement,
            OriginDeviceId = identity.LocalDeviceId,
            OriginInstanceId = identity.OriginInstanceId,
            OriginSequence = originSequence,
            PreviousKeyEpoch = previousKeyEpoch,
            ResultingKeyEpoch = replacement.KeyEpoch,
            PreviousMembershipEpoch = replacement.MembershipEpoch,
            ResultingMembershipEpoch = replacement.MembershipEpoch,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            OperationPayload = UserControlOperationEnvelopeUtil.SerializeKeyEpochReplacementPayload(payload)
        };
        UserControlOperationEnvelopeUtil.FillOriginAuthentication(envelope, identity);
        return envelope;
    }

}
