using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Repositories;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Models.Runtime;
using PasswordManagerLocal.Common.Tests.Fakes.Devices;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Backend.Services.Runtime;

internal sealed class SyncRuntimeEligibilityFixture : IAsyncDisposable
{
    public SqliteRepositoryTestDatabase Db { get; }
    public FakeDeviceIdentityService Identity { get; }
    private SyncRuntimeEligibilityFixture(SqliteRepositoryTestDatabase db, FakeDeviceIdentityService identity) { Db = db; Identity = identity; }




    public static async Task<SyncRuntimeEligibilityFixture> CreateAsync(IRevocationDeliveryActivity? activity = null)
    {
        var db = await SqliteRepositoryTestDatabase.CreateAsync(activity: activity);
        var local = new LocalDeviceIdentity();
        await db.DeviceIdentity.Create(local); await db.UnitOfWork.FlushWritesAsync();
        return new(db, new FakeDeviceIdentityService { LocalDeviceId = local.Id, OriginInstanceId = local.OriginInstanceId,
            IsSyncOn = false, SignPublicKey = [2], AgreementPublicKey = [1], FingerprintHex = new string('A', 64) });
    }


    public Task<SyncRuntimeEligibilityResult> EvaluateAsync() => new SyncRuntimeEligibilityRepository(Db.UnitOfWork, Identity).EvaluateAsync();


    public async Task<(User User, Device? Device)> AddProfileAsync(bool withRemote = true)
    {
        var user = new User { UsernameHash = Guid.NewGuid().ToByteArray(), UsernameSalt = [2], PasswordSalt = [3],
            EncryptedPayload = [4], EncryptedGeneralUserDataPayload = [5], EncryptedUserPasswordsDataPayload = [6],
            EncryptedUserDevicesDataPayload = [7], KeyEpoch = 1, MembershipEpoch = 2 };
        await Db.Users.AddAsync(user);
        await Db.LocalUserDevices.AddAsync(new LocalUserDevice { UserId = user.UId, LocalDeviceIdentityId = Identity.LocalDeviceId, IsSyncOn = true });
        await Db.UserMembershipAuthorizations.AddAsync(Member(user.UId, Identity.LocalDeviceId, Identity.OriginInstanceId,
            Identity.SignPublicKey, Identity.AgreementPublicKey, Identity.FingerprintHex));
        Device? remote = null;
        if (withRemote)
        {
            remote = new Device
            {
                IsTrusted = true,
                PublicKey = Guid.NewGuid().ToByteArray(),
                SignPublicKey = Guid.NewGuid().ToByteArray(),
                TlsCertFingerprint = Convert.ToHexString(Hashing.SHA256Hash(Guid.NewGuid().ToByteArray()))
            };
            await Db.Devices.AddAsync(remote);
            await Db.UserDevices.AddAsync(new UserDevice { UserId = user.UId, DeviceId = remote.Id, IsSyncOn = true });
            await Db.UserMembershipAuthorizations.AddAsync(Member(user.UId, remote.Id, Guid.NewGuid(), remote.SignPublicKey, remote.PublicKey, remote.TlsCertFingerprint));
        }
        await Db.UnitOfWork.FlushWritesAsync();
        return (user, remote);
    }


    private static UserMembershipAuthorization Member(Guid userId, Guid deviceId, Guid origin, byte[] signKey, byte[] agreementKey, string fingerprint) => new()
    {
        AuthorizationId = Guid.NewGuid(), UserId = userId, DeviceId = deviceId, OriginInstanceId = origin,
        SignPublicKey = signKey, SignPublicKeyHash = Hashing.SHA256Hash(signKey), AgreementPublicKeyHash = Hashing.SHA256Hash(agreementKey),
        TlsCertFingerprint = fingerprint, IsActive = true, StartedMembershipEpoch = 1, MinimumKeyEpoch = 1
    };


    public ValueTask DisposeAsync() => Db.DisposeAsync();
}
