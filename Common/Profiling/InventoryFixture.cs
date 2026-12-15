using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Models.Encrypted;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Utils;
using PasswordManagerLocal.Common.Backend.Internal.Serialization;
using PasswordManagerLocal.Common.Backend.Sync.ControlOperations;
using PasswordManagerLocal.Common.Backend.Sync.Snapshots;

namespace PasswordManagerLocal.Common.Profiling;

internal sealed class InventoryFixture(InventoryDataset dataset)
{
    internal static readonly DateTimeOffset FixtureTime = new(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly Random _random = new(dataset.Seed);

    internal Guid NextId() => new(NextBytes(16));


    internal async Task<HashSet<string>> SeedAsync(IServiceProvider services, FixtureDeviceIdentity local,
        FixtureDeviceIdentity peer, CancellationToken ct)
    {
        var localRow = new LocalDeviceIdentity
        {
            Id = local.LocalDeviceId,
            OriginInstanceId = local.OriginInstanceId,
            DeviceType = local.DeviceType,
            CreatedAt = local.CreatedAt
        };
        localRow.GenerateIntegrityHash();
        await services.GetRequiredService<IDeviceIdentityRepository>().Create(localRow, ct);

        var peerRow = new Device
        {
            Id = peer.LocalDeviceId,
            PublicKey = peer.AgreementPublicKey,
            SignPublicKey = peer.SignPublicKey,
            TlsCertFingerprint = peer.FingerprintHex,
            DeviceType = peer.DeviceType,
            IsTrusted = true,
            LastSync = FixtureTime.UtcDateTime,
            LastSeen = FixtureTime.UtcDateTime,
            LastModifiedAt = FixtureTime
        };
        await services.GetRequiredService<IDeviceRepository>().AddAsync(peerRow, ct);

        var users = services.GetRequiredService<IUserRepository>();
        var localLinks = services.GetRequiredService<ILocalUserDeviceRepository>();
        var peerLinks = services.GetRequiredService<IUserDeviceRepository>();
        var operations = services.GetRequiredService<IUserControlOperationRepository>();
        var snapshots = services.GetRequiredService<IUserSyncSnapshotRepository>();
        var revisionKnowledge = services.GetRequiredService<IUserRevisionKnowledgeRepository>();
        var expectedUsers = new HashSet<string>(StringComparer.Ordinal);

        for (var index = 0; index < dataset.LinkedUsers + dataset.UnrelatedUsers; index++)
        {
            var user = CreateUser(local);
            var linkedToPeer = index < dataset.LinkedUsers;
            await SeedControlHistoryAsync(operations, user, local, ct);
            await users.AddAsync(user, ct);
            await localLinks.AddAsync(new LocalUserDevice
            {
                UserId = user.UId,
                LocalDeviceIdentityId = local.LocalDeviceId,
                IsSyncOn = true
            }, ct);

            if (linkedToPeer)
            {
                await peerLinks.AddAsync(new UserDevice
                {
                    UserId = user.UId,
                    DeviceId = peer.LocalDeviceId,
                    IsSyncOn = true,
                    LastModifiedAt = FixtureTime
                }, ct);
                expectedUsers.Add(user.UId.ToString("N"));
            }

            Guid[] deviceIds = linkedToPeer ? [local.LocalDeviceId, peer.LocalDeviceId] : [local.LocalDeviceId];
            for (var revisionIndex = 0; revisionIndex < dataset.SnapshotsPerUser; revisionIndex++)
            {
                using var origin = new FixtureDeviceIdentity(NextId(), NextId(), FixtureTime);
                var snapshot = CreateSnapshot(user, origin, [.. deviceIds, origin.LocalDeviceId]);
                await snapshots.AddAsync(snapshot, ct);
                await revisionKnowledge.AddAsync(new UserRevisionKnowledge
                {
                    UserId = snapshot.UserId,
                    OriginDeviceId = snapshot.OriginDeviceId,
                    OriginInstanceId = snapshot.OriginInstanceId,
                    UserKeyEpoch = snapshot.UserKeyEpoch,
                    HighestStoredRevision = snapshot.OriginRevision,
                    HighestStoredSnapshotHash = snapshot.SnapshotHash,
                    LastUpdatedAtUtc = snapshot.ReceivedAtUtc
                }, ct);
            }
        }

        await services.GetRequiredService<IUnitOfWork>().FlushWritesAsync(ct);
        return expectedUsers;
    }


    private User CreateUser(FixtureDeviceIdentity local)
    {
        var user = new User
        {
            UId = NextId(),
            UsernameSalt = NextBytes(32),
            UsernameHash = NextBytes(32),
            PasswordSalt = NextBytes(32),
            EncryptedPayload = NextBytes(96),
            EncryptedGeneralUserDataPayload = NextBytes(512),
            EncryptedUserPasswordsDataPayload = NextBytes(dataset.PasswordPayloadBytes),
            EncryptedUserDevicesDataPayload = NextBytes(512),
            KeyEpoch = 1,
            MembershipEpoch = 1,
            LastModifiedAt = FixtureTime,
            UserDataLastModifiedAt = FixtureTime,
            GeneralUserDataLastModifiedAt = FixtureTime,
            UserPasswordsDataLastModifiedAt = FixtureTime,
            UserDevicesDataLastModifiedAt = FixtureTime
        };
        user.SetGeneralUserDataVersion(new SyncVersionStamp
        {
            PhysicalTimeUnixMilliseconds = FixtureTime.ToUnixTimeMilliseconds(),
            OriginDeviceId = local.LocalDeviceId,
            OriginInstanceId = local.OriginInstanceId
        });
        return user;
    }


    private async Task SeedControlHistoryAsync(IUserControlOperationRepository operations, User user,
        FixtureDeviceIdentity local, CancellationToken ct)
    {
        for (var sequence = 1; sequence <= dataset.ControlOperationsPerUser; sequence++)
        {
            user.KeyEpoch = sequence + 1;
            var payload = UserControlOperationEnvelopeUtil.CreateKeyEpochReplacementPayload(user, sequence);
            var envelope = new UserControlOperationEnvelope
            {
                OperationId = NextId(),
                UserId = user.UId,
                OperationType = UserControlOperationType.KeyEpochReplacement,
                OriginDeviceId = local.LocalDeviceId,
                OriginInstanceId = local.OriginInstanceId,
                OriginSequence = sequence,
                PreviousKeyEpoch = payload.PreviousKeyEpoch,
                ResultingKeyEpoch = payload.ResultingKeyEpoch,
                PreviousMembershipEpoch = payload.MembershipEpoch,
                ResultingMembershipEpoch = payload.MembershipEpoch,
                CreatedAtUtc = FixtureTime.AddSeconds(sequence),
                OperationPayload = UserControlOperationEnvelopeUtil.SerializeKeyEpochReplacementPayload(payload)
            };
            UserControlOperationEnvelopeUtil.FillOriginAuthentication(envelope, local);
            var storedOperation = UserControlOperationMapping.ToStoredOperation(envelope,
                UserControlOperationEnvelopeUtil.Serialize(envelope), UserControlOperationStatus.Applied,
                envelope.CreatedAtUtc, envelope.CreatedAtUtc);
            await operations.AddAsync(storedOperation, ct);
        }
    }


    private UserSyncSnapshot CreateSnapshot(User user, FixtureDeviceIdentity origin, List<Guid> deviceIds)
    {
        var payload = new UserSyncPayload
        {
            UId = user.UId,
            UsernameHash = user.UsernameHash,
            UsernameSalt = user.UsernameSalt,
            GeneralUserDataVersion = user.GetGeneralUserDataVersion(),
            PasswordSalt = user.PasswordSalt,
            EncryptedPayload = user.EncryptedPayload,
            EncryptedGeneralUserDataPayload = user.EncryptedGeneralUserDataPayload,
            EncryptedUserPasswordsDataPayload = user.EncryptedUserPasswordsDataPayload,
            EncryptedUserDevicesDataPayload = user.EncryptedUserDevicesDataPayload,
            UserDataLastModifiedAt = user.UserDataLastModifiedAt,
            GeneralUserDataLastModifiedAt = user.GeneralUserDataLastModifiedAt,
            UserPasswordsDataLastModifiedAt = user.UserPasswordsDataLastModifiedAt,
            UserDevicesDataLastModifiedAt = user.UserDevicesDataLastModifiedAt,
            DeviceIds = deviceIds
        };
        var createdAt = FixtureTime.AddMinutes(1);
        payload.IntegrityHash = SyncCryptoUtil.CalculateUserHash(payload, createdAt.ToUnixTimeMilliseconds());
        var envelope = new UserSnapshotEnvelope
        {
            UserId = user.UId,
            UserKeyEpoch = user.KeyEpoch,
            MembershipEpoch = user.MembershipEpoch,
            OriginDeviceId = origin.LocalDeviceId,
            OriginInstanceId = origin.OriginInstanceId,
            OriginRevision = 1,
            CreatedAtUtc = createdAt,
            User = payload
        };
        UserSnapshotEnvelopeUtil.FillOriginAuthentication(envelope, origin);

        return new UserSyncSnapshot
        {
            Id = NextId(),
            UserId = envelope.UserId,
            OriginDeviceId = envelope.OriginDeviceId,
            OriginInstanceId = envelope.OriginInstanceId,
            OriginRevision = envelope.OriginRevision,
            UserKeyEpoch = envelope.UserKeyEpoch,
            MembershipEpoch = envelope.MembershipEpoch,
            CreatedAtUtc = envelope.CreatedAtUtc,
            ReceivedAtUtc = envelope.CreatedAtUtc,
            SnapshotHash = envelope.SnapshotHash,
            OriginSignPublicKey = envelope.OriginSignPublicKey,
            OriginSignature = envelope.OriginSignature,
            EnvelopePayload = JsonSerializer.SerializeToUtf8Bytes(envelope, BackendJsonSerializerContext.Default.UserSnapshotEnvelope),
            Status = UserSyncSnapshotStatus.Pending
        };
    }


    private byte[] NextBytes(int length)
    {
        var bytes = new byte[length];
        _random.NextBytes(bytes);
        return bytes;
    }
}
