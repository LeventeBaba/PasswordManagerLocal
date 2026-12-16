using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSec.Cryptography;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Services;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Sync.ControlOperations;
using PasswordManagerLocal.Common.Backend.Sync.Snapshots;
using PasswordManagerLocal.Common.Tests.Fakes.Devices;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Security.Cryptography;
using System.Text.Json;

using MSTestAssert = Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

[TestClass]
public sealed class UserMembershipAuthorizationServiceTests
{
    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    [TestCategory("Security")]
    public async Task RelayedAddition_UsesSignedOperationAsCanonicalAuthorizationIdentityAndEnrollmentTime()
    {
        await using var firstDatabase = await SqliteRepositoryTestDatabase.CreateAsync();
        await using var secondDatabase = await SqliteRepositoryTestDatabase.CreateAsync();
        using var firstSigningKey = Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters());
        using var secondSigningKey = Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters());
        var firstIdentity = CreateIdentity(firstSigningKey);
        var secondIdentity = CreateIdentity(secondSigningKey);
        var userId = Guid.NewGuid();
        var addedDeviceId = Guid.NewGuid();
        var addedOriginId = Guid.NewGuid();
        var signPublicKey = Enumerable.Repeat((byte)0x52, 32).ToArray();
        var agreementPublicKey = Enumerable.Repeat((byte)0x62, 32).ToArray();
        var payload = UserControlOperationEnvelopeUtil.CreateDeviceAdditionPayload(
            userId, 1, 1, addedDeviceId, addedOriginId, signPublicKey, agreementPublicKey,
            new string('C', 64), DeviceType.AndroidMobile);
        var operationId = Guid.NewGuid();
        var operationHash = RandomNumberGenerator.GetBytes(32);
        var enrolledAtUtc = new DateTimeOffset(2026, 9, 30, 17, 45, 0, TimeSpan.Zero);

        var firstService = new UserMembershipAuthorizationService(
            firstDatabase.UserMembershipAuthorizations, firstDatabase.UserOriginRemovalCutoffs, firstIdentity);
        var secondService = new UserMembershipAuthorizationService(
            secondDatabase.UserMembershipAuthorizations, secondDatabase.UserOriginRemovalCutoffs, secondIdentity);

        var first = await firstService.AuthorizeAdditionAsync(payload, operationId, operationHash, enrolledAtUtc);
        var second = await secondService.AuthorizeAdditionAsync(payload, operationId, operationHash, enrolledAtUtc);

        MSTestAssert.AreEqual(operationId, first.AuthorizationId);
        MSTestAssert.AreEqual(operationId, second.AuthorizationId);
        MSTestAssert.AreEqual(first.AuthorizationId, second.AuthorizationId);
        MSTestAssert.AreEqual(enrolledAtUtc, first.CreatedAtUtc);
        MSTestAssert.AreEqual(enrolledAtUtc, second.CreatedAtUtc);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    [TestCategory("Security")]
    public async Task HistoricalAuthorization_UsesExactInstallationKeyAndSurvivesCurrentDeviceDeletion()
    {
        await using var database = await SqliteRepositoryTestDatabase.CreateAsync();
        using var signingKey = Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters());
        using var substitutedKey = Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters());
        var identity = CreateIdentity(signingKey);
        var user = CreateUser();
        var device = CreateDevice(identity.LocalDeviceId, identity.SignPublicKey, identity.AgreementPublicKey, identity.FingerprintHex);
        var link = new UserDevice { UserId = user.UId, DeviceId = device.Id, IsSyncOn = true, IsDeleted = false };
        link.GenerateIntegrityHash();
        await database.Users.AddAsync(user);
        await database.Devices.AddAsync(device);
        await database.UserDevices.AddAsync(link);

        var service = new UserMembershipAuthorizationService(database.UserMembershipAuthorizations, database.UserOriginRemovalCutoffs, identity);
        var genesis = await service.CreateGenesisAsync(user);
        await database.UnitOfWork.FlushWritesAsync();

        database.Devices.Delete(device);
        await database.UnitOfWork.FlushWritesAsync();

        var valid = CreateSnapshot(user.UId, identity.LocalDeviceId, identity.OriginInstanceId, membershipEpoch: 1, keyEpoch: 1, revision: 1, signingKey);
        var verified = await service.VerifySnapshotAuthorAsync(valid);
        MSTestAssert.AreEqual(genesis.AuthorizationId, verified.AuthorizationId);
        MSTestAssert.IsFalse(await database.Devices.ExistsAsync(device.Id));
        MSTestAssert.IsNotNull(await database.UserMembershipAuthorizations.GetByIdAsync(genesis.AuthorizationId));

        var substituted = CreateSnapshot(user.UId, identity.LocalDeviceId, identity.OriginInstanceId, 1, 1, 2, substitutedKey);
        await MSTestAssert.ThrowsExactlyAsync<InvalidDataException>(() => service.VerifySnapshotAuthorAsync(substituted));

        var neverAuthorized = CreateSnapshot(user.UId, Guid.NewGuid(), Guid.NewGuid(), 1, 1, 1, signingKey);
        await MSTestAssert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => service.VerifySnapshotAuthorAsync(neverAuthorized));
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    [TestCategory("Security")]
    public async Task RemovedOrigin_AcceptsExactSnapshotAndControlCutoffs_AndRejectsContentAboveThem()
    {
        await using var database = await SqliteRepositoryTestDatabase.CreateAsync();
        using var signingKey = Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters());
        var identity = CreateIdentity(signingKey);
        var user = CreateUser();
        await database.Users.AddAsync(user);
        var service = new UserMembershipAuthorizationService(database.UserMembershipAuthorizations, database.UserOriginRemovalCutoffs, identity);
        var authorization = await service.CreateGenesisAsync(user);
        await database.UnitOfWork.FlushWritesAsync();

        var operationId = Guid.NewGuid();
        var operationHash = Enumerable.Repeat((byte)0x5A, 32).ToArray();
        var removal = new DeviceRemovalPayload
        {
            UserId = user.UId,
            RemovedDeviceId = identity.LocalDeviceId,
            PreviousMembershipEpoch = 1,
            ResultingMembershipEpoch = 2,
            KeyEpoch = 2,
            Origins =
            [
                CreateCutoff(authorization, keyEpoch: 1, snapshotRevision: 3, controlSequence: 4),
                CreateCutoff(authorization, keyEpoch: 2, snapshotRevision: 7, controlSequence: 4)
            ]
        };
        UserControlOperationEnvelopeUtil.FinalizeDeviceRemovalPayload(removal);
        await service.EndAuthorizationAsync(authorization, removal, operationId, operationHash, DateTimeOffset.UtcNow);
        await database.UnitOfWork.FlushWritesAsync();

        // Historical snapshots within a valid cutoff remain verifiable, but that
        // evidence cannot restore the removed installation's current authority.
        await MSTestAssert.ThrowsExactlyAsync<UnauthorizedAccessException>(() =>
            service.VerifyLocalInstallationAsync(user.UId, 2, 2));
        await service.VerifySnapshotAuthorAsync(CreateSnapshot(user.UId, identity.LocalDeviceId, identity.OriginInstanceId, 1, 1, 3, signingKey));
        await service.VerifySnapshotAuthorAsync(CreateSnapshot(user.UId, identity.LocalDeviceId, identity.OriginInstanceId, 1, 2, 7, signingKey));
        await MSTestAssert.ThrowsExactlyAsync<UnauthorizedAccessException>(() =>
            service.VerifySnapshotAuthorAsync(CreateSnapshot(user.UId, identity.LocalDeviceId, identity.OriginInstanceId, 1, 1, 4, signingKey)));
        await MSTestAssert.ThrowsExactlyAsync<UnauthorizedAccessException>(() =>
            service.VerifySnapshotAuthorAsync(CreateSnapshot(user.UId, identity.LocalDeviceId, identity.OriginInstanceId, 1, 2, 8, signingKey)));

        await service.VerifyControlAuthorAsync(CreateControl(user.UId, identity, signingKey, sequence: 4));
        await MSTestAssert.ThrowsExactlyAsync<UnauthorizedAccessException>(() =>
            service.VerifyControlAuthorAsync(CreateControl(user.UId, identity, signingKey, sequence: 5)));

        var cutoffs = await database.UserOriginRemovalCutoffs.ListForOriginAsync(user.UId, identity.LocalDeviceId, identity.OriginInstanceId);
        MSTestAssert.HasCount(2, cutoffs);
        MSTestAssert.AreEqual(2L, (await database.UserMembershipAuthorizations.GetByIdAsync(authorization.AuthorizationId))!.MaximumKeyEpoch);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    [TestCategory("Security")]
    public async Task Readdition_RejectsRemovedOriginAndAuthorizesOnlyANewInstallationOrigin()
    {
        await using var database = await SqliteRepositoryTestDatabase.CreateAsync();
        using var signingKey = Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters());
        var identity = CreateIdentity(signingKey);
        var user = CreateUser();
        await database.Users.AddAsync(user);
        var service = new UserMembershipAuthorizationService(database.UserMembershipAuthorizations, database.UserOriginRemovalCutoffs, identity);
        var genesis = await service.CreateGenesisAsync(user);
        var removal = new DeviceRemovalPayload
        {
            UserId = user.UId,
            RemovedDeviceId = identity.LocalDeviceId,
            PreviousMembershipEpoch = 1,
            ResultingMembershipEpoch = 2,
            KeyEpoch = 1,
            Origins = [CreateCutoff(genesis, keyEpoch: 1, snapshotRevision: 0, controlSequence: 0)]
        };
        UserControlOperationEnvelopeUtil.FinalizeDeviceRemovalPayload(removal);
        await service.EndAuthorizationAsync(genesis, removal, Guid.NewGuid(), RandomNumberGenerator.GetBytes(32), DateTimeOffset.UtcNow);
        await database.UnitOfWork.FlushWritesAsync();

        var reusedOrigin = UserControlOperationEnvelopeUtil.CreateDeviceAdditionPayload(
            user.UId, 1, 2, identity.LocalDeviceId, identity.OriginInstanceId,
            identity.SignPublicKey, identity.AgreementPublicKey, identity.FingerprintHex, identity.DeviceType);
        await MSTestAssert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            service.AuthorizeAdditionAsync(reusedOrigin, Guid.NewGuid(), RandomNumberGenerator.GetBytes(32), DateTimeOffset.UtcNow));

        var newOrigin = Guid.NewGuid();
        var readdition = UserControlOperationEnvelopeUtil.CreateDeviceAdditionPayload(
            user.UId, 1, 2, identity.LocalDeviceId, newOrigin,
            identity.SignPublicKey, identity.AgreementPublicKey, identity.FingerprintHex, identity.DeviceType);
        var authorized = await service.AuthorizeAdditionAsync(readdition, Guid.NewGuid(), RandomNumberGenerator.GetBytes(32), DateTimeOffset.UtcNow);

        MSTestAssert.AreEqual(newOrigin, authorized.OriginInstanceId);
        MSTestAssert.IsTrue(authorized.IsActive);
        MSTestAssert.AreEqual(3L, authorized.StartedMembershipEpoch);
    }


    [TestMethod]
    [DataRow(1L)]
    [DataRow(2L)]
    [DataRow(3L)]
    [TestCategory("Backend")]
    [TestCategory("Security")]
    public async Task IncompleteRemovalKeyRange_IsRejectedBeforeAuthorizationOrCutoffsChange(long missingEpoch)
    {
        await using var database = await SqliteRepositoryTestDatabase.CreateAsync();
        using var signingKey = Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters());
        var identity = CreateIdentity(signingKey);
        var user = CreateUser();
        var service = new UserMembershipAuthorizationService(database.UserMembershipAuthorizations, database.UserOriginRemovalCutoffs, identity);
        var authorization = await service.CreateGenesisAsync(user);
        await database.UnitOfWork.FlushWritesAsync();
        var removal = new DeviceRemovalPayload
        {
            UserId = user.UId, RemovedDeviceId = identity.LocalDeviceId,
            PreviousMembershipEpoch = 1, ResultingMembershipEpoch = 2, KeyEpoch = 3,
            Origins = Enumerable.Range(1, 3).Where(epoch => epoch != missingEpoch)
                .Select(epoch => CreateCutoff(authorization, epoch, 0, 0)).ToList()
        };
        UserControlOperationEnvelopeUtil.FinalizeDeviceRemovalPayload(removal);

        await MSTestAssert.ThrowsExactlyAsync<InvalidDataException>(() => service.EndAuthorizationAsync(
            authorization, removal, Guid.NewGuid(), RandomNumberGenerator.GetBytes(32), DateTimeOffset.UtcNow));
        // Even a caller that saves after catching the error must not persist a partial removal.
        await database.UnitOfWork.FlushWritesAsync();
        MSTestAssert.IsTrue((await database.UserMembershipAuthorizations.GetByIdAsync(authorization.AuthorizationId))!.IsActive);
        MSTestAssert.AreEqual(0, (await database.UserOriginRemovalCutoffs.ListForUserAsync(user.UId)).Count);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Security")]
    public async Task ConflictingLaterCutoff_DoesNotLeaveEarlierCutoffOrEndedAuthorizationTracked()
    {
        await using var database = await SqliteRepositoryTestDatabase.CreateAsync();
        using var signingKey = Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters());
        var identity = CreateIdentity(signingKey);
        var user = CreateUser();
        var service = new UserMembershipAuthorizationService(database.UserMembershipAuthorizations, database.UserOriginRemovalCutoffs, identity);
        var authorization = await service.CreateGenesisAsync(user);
        await database.UserOriginRemovalCutoffs.AddAsync(new UserOriginRemovalCutoff
        {
            UserId = user.UId, DeviceId = identity.LocalDeviceId, OriginInstanceId = identity.OriginInstanceId,
            UserKeyEpoch = 2, AuthorizationId = authorization.AuthorizationId,
            RemovalOperationId = Guid.NewGuid(), RemovalOperationHash = RandomNumberGenerator.GetBytes(32),
            ResultingMembershipEpoch = 2
        });
        await database.UnitOfWork.FlushWritesAsync();
        var removal = new DeviceRemovalPayload
        {
            UserId = user.UId, RemovedDeviceId = identity.LocalDeviceId,
            PreviousMembershipEpoch = 1, ResultingMembershipEpoch = 2, KeyEpoch = 2,
            Origins = [CreateCutoff(authorization, 1, 0, 0), CreateCutoff(authorization, 2, 0, 0)]
        };
        UserControlOperationEnvelopeUtil.FinalizeDeviceRemovalPayload(removal);

        await MSTestAssert.ThrowsExactlyAsync<InvalidOperationException>(() => service.EndAuthorizationAsync(
            authorization, removal, Guid.NewGuid(), RandomNumberGenerator.GetBytes(32), DateTimeOffset.UtcNow));
        await database.UnitOfWork.FlushWritesAsync();
        MSTestAssert.IsTrue((await database.UserMembershipAuthorizations.GetByIdAsync(authorization.AuthorizationId))!.IsActive);
        var retained = await database.UserOriginRemovalCutoffs.ListForUserAsync(user.UId);
        MSTestAssert.AreEqual(1, retained.Count);
        MSTestAssert.AreEqual(2L, retained[0].UserKeyEpoch);
    }


    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task OptionalMembershipHashes_NullAndEmptyStorageRemainAbsentAndDoNotBlockRemoval(bool emptyBlobs)
    {
        await using var database = await SqliteRepositoryTestDatabase.CreateAsync();
        using var signingKey = Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters());
        var identity = CreateIdentity(signingKey);
        var user = CreateUser();
        var service = new UserMembershipAuthorizationService(database.UserMembershipAuthorizations, database.UserOriginRemovalCutoffs, identity);
        var authorization = await service.CreateGenesisAsync(user);
        await database.UnitOfWork.FlushWritesAsync();
        if (emptyBlobs)
        {
            // Seed the actual persisted representation rather than going through a
            // model setter that already canonicalizes an empty optional hash.
            await database.UnitOfWork.ExecuteFixtureSqlAsync(
                """
                UPDATE "UserMembershipAuthorizations"
                SET "AdditionOperationHash" = X'', "RemovalOperationHash" = X''
                WHERE "AuthorizationId" = $id;
                """, ("$id", authorization.AuthorizationId));
        }
        var retained = (await database.UserMembershipAuthorizations.GetByIdAsync(authorization.AuthorizationId))!;
        MSTestAssert.IsNull(retained.AdditionOperationHash);
        MSTestAssert.IsNull(retained.RemovalOperationHash);
        PasswordManagerLocal.Common.Backend.Sync.Tombstones.TombstoneGarbageCollectionRules.ValidateEvidenceStructure(
            user.UId, 1, 1, [retained], [], []);

        var removal = new DeviceRemovalPayload
        {
            UserId = user.UId, RemovedDeviceId = identity.LocalDeviceId,
            PreviousMembershipEpoch = 1, ResultingMembershipEpoch = 2, KeyEpoch = 1,
            Origins = [CreateCutoff(retained, 1, 0, 0)]
        };
        UserControlOperationEnvelopeUtil.FinalizeDeviceRemovalPayload(removal);
        await service.EndAuthorizationAsync(retained, removal, Guid.NewGuid(), RandomNumberGenerator.GetBytes(32), DateTimeOffset.UtcNow);
        await database.UnitOfWork.FlushWritesAsync();
        var ended = (await database.UserMembershipAuthorizations.GetByIdAsync(authorization.AuthorizationId))!;
        MSTestAssert.IsFalse(ended.IsActive);
        MSTestAssert.HasCount(32, ended.RemovalOperationHash!);
        MSTestAssert.HasCount(1, await database.UserOriginRemovalCutoffs.ListForUserAsync(user.UId));
    }


    [TestMethod]
    [TestCategory("Recovery")]
    [TestCategory("EnrollmentSecurity")]
    [DataRow("healthy")]
    [DataRow("missing")]
    [DataRow("removed")]
    [DataRow("different-origin")]
    [DataRow("different-signing-key")]
    [DataRow("different-agreement-key")]
    [DataRow("different-fingerprint")]
    [DataRow("future-membership")]
    [DataRow("wrong-key-epoch")]
    [DataRow("contradictory-removal")]
    public async Task LocalRecoveryAuthority_RequiresExactCurrentInstallation(string condition)
    {
        await using var database = await SqliteRepositoryTestDatabase.CreateAsync();
        using var signingKey = Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters());
        var identity = CreateIdentity(signingKey);
        var user = CreateUser();
        await database.Users.AddAsync(user);
        var service = new UserMembershipAuthorizationService(database.UserMembershipAuthorizations,
            database.UserOriginRemovalCutoffs, identity);
        var authorization = await service.CreateGenesisAsync(user);
        await database.UnitOfWork.FlushWritesAsync();
        var oldOrigin = identity.OriginInstanceId;
        var oldDevice = identity.LocalDeviceId;
        switch (condition)
        {
            case "missing": database.UserMembershipAuthorizations.DeleteRange([authorization]); break;
            case "removed": authorization.IsActive = false; authorization.EndedMembershipEpoch = 2; break;
            case "different-origin": identity.OriginInstanceId = Guid.NewGuid(); break;
            case "different-signing-key": identity.SignPublicKey = Enumerable.Repeat((byte)0x99, 32).ToArray(); break;
            case "different-agreement-key": identity.AgreementPublicKey = Enumerable.Repeat((byte)0x99, 32).ToArray(); break;
            case "different-fingerprint": identity.FingerprintHex = new string('B', 64); break;
            case "future-membership": authorization.StartedMembershipEpoch = 2; break;
            case "wrong-key-epoch": authorization.MinimumKeyEpoch = 2; break;
            case "contradictory-removal": authorization.RemovalOperationId = Guid.NewGuid(); break;
        }
        if (condition != "missing") database.UserMembershipAuthorizations.Update(authorization);
        await database.UnitOfWork.FlushWritesAsync();
        if (condition == "healthy")
            MSTestAssert.AreEqual(authorization.AuthorizationId,
                (await service.VerifyLocalInstallationAsync(user.UId, 1, 1)).AuthorizationId);
        else
            await MSTestAssert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => service.VerifyLocalInstallationAsync(user.UId, 1, 1));
        MSTestAssert.AreEqual(oldDevice, identity.LocalDeviceId);
        MSTestAssert.AreEqual(condition == "missing" ? 0 : 1,
            (await database.UserMembershipAuthorizations.ListForUserAsync(user.UId)).Count);
        MSTestAssert.AreEqual(0, (await database.UserControlOperations.ListForUserAsync(user.UId)).Count);
        MSTestAssert.AreEqual(condition == "different-origin" ? false : true, oldOrigin == identity.OriginInstanceId);
    }


    private static DeviceRemovalOriginCutoffPayload CreateCutoff(UserMembershipAuthorization authorization, long keyEpoch, long snapshotRevision, long controlSequence) =>
        new()
        {
            AuthorizationId = authorization.AuthorizationId,
            OriginInstanceId = authorization.OriginInstanceId,
            UserKeyEpoch = keyEpoch,
            HighestAcceptedSnapshotRevision = snapshotRevision,
            HighestAcceptedControlSequence = controlSequence,
            SignPublicKeyHash = authorization.SignPublicKeyHash.ToArray(),
            AdditionOperationId = authorization.AdditionOperationId,
            AdditionOperationHash = authorization.AdditionOperationHash?.ToArray()
        };


    private static UserControlOperationEnvelope CreateControl(Guid userId, FakeDeviceIdentityService identity, Key key, long sequence)
    {
        var targetSigningKey = Enumerable.Repeat((byte)0x31, 32).ToArray();
        var targetAgreementKey = Enumerable.Repeat((byte)0x41, 32).ToArray();
        var payload = UserControlOperationEnvelopeUtil.CreateDeviceAdditionPayload(
            userId,
            keyEpoch: 1,
            previousMembershipEpoch: 1,
            Guid.NewGuid(),
            Guid.NewGuid(),
            targetSigningKey,
            targetAgreementKey,
            new string('B', 64),
            DeviceType.AndroidMobile);
        var envelope = new UserControlOperationEnvelope
        {
            OperationId = Guid.NewGuid(),
            UserId = userId,
            OperationType = UserControlOperationType.DeviceAddition,
            OriginDeviceId = identity.LocalDeviceId,
            OriginInstanceId = identity.OriginInstanceId,
            OriginSequence = sequence,
            PreviousKeyEpoch = 1,
            ResultingKeyEpoch = 1,
            PreviousMembershipEpoch = 1,
            ResultingMembershipEpoch = 2,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            OperationPayload = UserControlOperationEnvelopeUtil.SerializeDeviceAdditionPayload(payload)
        };
        UserControlOperationEnvelopeUtil.FillOriginAuthentication(envelope, identity);
        return envelope;
    }


    private static UserSnapshotEnvelope CreateSnapshot(Guid userId, Guid deviceId, Guid originId, long membershipEpoch, long keyEpoch, long revision, Key signingKey)
    {
        var createdAt = DateTimeOffset.UtcNow;
        var payload = new UserSyncPayload
        {
            UId = userId,
            UsernameHash = Enumerable.Repeat((byte)0x01, 32).ToArray(), UsernameSalt = Enumerable.Repeat((byte)0x02, 32).ToArray(),
            GeneralUserDataVersion = new() { PhysicalTimeUnixMilliseconds = 1_000 + revision, LogicalCounter = 0, OriginDeviceId = deviceId, OriginInstanceId = originId },
            PasswordSalt = [0x03],
            EncryptedPayload = [0x04], EncryptedGeneralUserDataPayload = [0x05],
            EncryptedUserPasswordsDataPayload = [0x06], EncryptedUserDevicesDataPayload = [0x07],
            UserDataLastModifiedAt = createdAt, GeneralUserDataLastModifiedAt = createdAt,
            UserPasswordsDataLastModifiedAt = createdAt, UserDevicesDataLastModifiedAt = createdAt,
            DeviceIds = [deviceId]
        };
        payload.IntegrityHash = SyncCryptoUtil.CalculateUserHash(payload, createdAt.ToUnixTimeMilliseconds());
        var envelope = new UserSnapshotEnvelope
        {
            UserId = userId, OriginDeviceId = deviceId, OriginInstanceId = originId,
            OriginRevision = revision, UserKeyEpoch = keyEpoch, MembershipEpoch = membershipEpoch,
            CreatedAtUtc = createdAt, User = payload
        };
        var identity = CreateIdentity(signingKey, deviceId, originId);
        UserSnapshotEnvelopeUtil.FillOriginAuthentication(envelope, identity);
        return envelope;
    }


    private static FakeDeviceIdentityService CreateIdentity(Key key, Guid? deviceId = null, Guid? originId = null) =>
        new()
        {
            LocalDeviceId = deviceId ?? Guid.NewGuid(),
            OriginInstanceId = originId ?? Guid.NewGuid(),
            SignPublicKey = key.PublicKey.Export(KeyBlobFormat.RawPublicKey),
            AgreementPublicKey = Enumerable.Repeat((byte)0x22, 32).ToArray(),
            FingerprintHex = new string('A', 64),
            SignHandler = bytes => SignatureAlgorithm.Ed25519.Sign(key, bytes)
        };


    private static Device CreateDevice(Guid id, byte[] signKey, byte[] agreementKey, string fingerprint)
    {
        var device = new Device
        {
            Id = id, SignPublicKey = signKey.ToArray(), PublicKey = agreementKey.ToArray(),
            TlsCertFingerprint = fingerprint, DeviceType = DeviceType.WindowsPc, IsTrusted = true
        };
        device.GenerateIntegrityHash();
        return device;
    }


    private static User CreateUser()
    {
        var now = DateTimeOffset.UtcNow;
        var user = new User
        {
            UId = Guid.NewGuid(), UsernameHash = [1], UsernameSalt = [2], PasswordSalt = [3],
            EncryptedPayload = [4], EncryptedGeneralUserDataPayload = [5],
            EncryptedUserPasswordsDataPayload = [6], EncryptedUserDevicesDataPayload = [7],
            KeyEpoch = 1, MembershipEpoch = 1, LastModifiedAt = now, UserDataLastModifiedAt = now,
            GeneralUserDataLastModifiedAt = now, UserPasswordsDataLastModifiedAt = now, UserDevicesDataLastModifiedAt = now
        };
        user.GenerateIntegrityHash();
        return user;
    }
}
