using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Abstractions.Sync.Discovery;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Models.Encrypted;
using PasswordManagerLocal.Common.Backend.Services;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Tests.Fakes.Devices;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Delivery;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Runtime;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Security.Cryptography;
using System.Text;
using PasswordManagerLocal.Common.Backend.Sync.Discovery;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Devices;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Vault;
using PasswordManagerLocal.Common.Backend.Sync.ControlOperations;
using PasswordManagerLocal.Common.Core.Exceptions;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

[TestClass]
public sealed class DeviceServiceTests
{
    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task SetLocalUserSyncOn_DisableThenEnable_PersistsAndQueuesRequiredCatchUp()
    {
        using var host = new BackendTestHost();
        var auth = host.Services.GetRequiredService<IAuthService>();
        var userSessions = host.Services.GetRequiredService<IUserSessionService>();
        var service = host.Services.GetRequiredService<IDeviceService>();
        var userDevices = (FakeUserDeviceRepository)host.Services.GetRequiredService<IUserDeviceRepository>();
        var localUsers = (FakeLocalUserDeviceRepository)host.Services.GetRequiredService<ILocalUserDeviceRepository>();
        var queue = host.Services.GetRequiredService<FakeSyncQueueService>();
        var runtime = (FakeSyncRuntimeService)host.Services.GetRequiredService<ISyncRuntimeService>();
        var identity = (FakeDeviceIdentityService)host.Services.GetRequiredService<IDeviceIdentityService>();
        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("device_sync_toggle"));
        var userId = userSessions.GetUidFromToken(token);
        var activeDevice = CreateRemoteDevice();
        var deletedDevice = CreateRemoteDevice();
        await userDevices.AddAsync(CreateLink(userId, activeDevice, true, false));
        await userDevices.AddAsync(CreateLink(userId, deletedDevice, false, true));
        var baselineRefreshCalls = runtime.RefreshSyncEnabledCalls;

        await service.SetLocalUserSyncOnAsync(token, false);

        Assert.IsFalse(await localUsers.IsSyncOnAsync(userId));
        Assert.AreEqual(baselineRefreshCalls + 1, runtime.RefreshSyncEnabledCalls);

        await service.SetLocalUserSyncOnAsync(token, true);

        Assert.IsTrue(await localUsers.IsSyncOnAsync(userId));
        Assert.AreEqual(baselineRefreshCalls + 2, runtime.RefreshSyncEnabledCalls);
        Assert.IsTrue(queue.UserCatchUpRequests.Contains((userId, activeDevice.Id)));
        Assert.IsTrue(queue.EnqueuedForDevices.Any(entry =>
            entry.TargetDeviceId == deletedDevice.Id &&
            entry.Item.ModelType == SyncModelType.UserDevice &&
            entry.Item.ChangeType == SyncChangeType.Deleted));
        Assert.AreNotEqual(identity.LocalDeviceId, activeDevice.Id);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task GetUserDevices_PresentsMissingEncryptedMetadata_WithoutPersistingIt()
    {
        using var host = new BackendTestHost();
        var auth = host.Services.GetRequiredService<IAuthService>();
        var userSessions = host.Services.GetRequiredService<IUserSessionService>();
        var userDataReader = host.Services.GetRequiredService<IUserDataReaderService>();
        var service = host.Services.GetRequiredService<IDeviceService>();
        var userDevices = (FakeUserDeviceRepository)host.Services.GetRequiredService<IUserDeviceRepository>();
        var devices = (FakeDeviceRepository)host.Services.GetRequiredService<IDeviceRepository>();
        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("device_list"));
        var userId = userSessions.GetUidFromToken(token);
        var remote = CreateRemoteDevice();
        remote.LastSeen = DateTime.UtcNow.AddMinutes(-2);
        devices.Seed(remote);
        await userDevices.AddAsync(CreateLink(userId, remote, true, false));

        using var before = await userDataReader.GetLoadAndVerifyUserDataBundleAsync(token);
        var generation = before.CanonicalGeneration?.ToArray();
        var result = await service.GetUserDevicesAsync(token);

        Assert.HasCount(2, result);
        Assert.IsTrue(result[0].IsCurrentDevice);
        var remoteResponse = result.Single(item => item.DeviceId == remote.Id);
        Assert.IsFalse(remoteResponse.IsCurrentDevice);
        Assert.IsTrue(remoteResponse.IsSyncOn);
        Assert.IsFalse(remoteResponse.IsOnline);
        Assert.AreEqual(remote.TlsCertFingerprint, remoteResponse.TlsCertFingerprint);
        Assert.IsFalse(string.IsNullOrWhiteSpace(remoteResponse.Name));
        Assert.IsNotNull(remoteResponse.LastSync);
        Assert.IsNotNull(remoteResponse.LastSeen);
        Assert.IsNull(remoteResponse.LastLoginDate);
        Assert.IsNull(remoteResponse.PreviousLoginDate);

        var localResponse = result.Single(item => item.IsCurrentDevice);
        Assert.IsNull(localResponse.LastSync);
        Assert.IsNull(localResponse.LastSeen);
        Assert.IsNotNull(localResponse.LastLoginDate);
        Assert.IsNull(localResponse.PreviousLoginDate);
        Assert.IsTrue(localResponse.IsOnline);

        using var bundle = await userDataReader.GetLoadAndVerifyUserDataBundleAsync(token);
        Assert.IsFalse(bundle.UserDevicesData.Devices.Any(device => device.Id == remote.Id));
        CollectionAssert.AreEqual(generation!, bundle.CanonicalGeneration!);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task GetUserDevices_UsesCachedPresence_AndNeverStartsProbes()
    {
        using var host = new BackendTestHost();
        var auth = host.Services.GetRequiredService<IAuthService>();
        var userSessions = host.Services.GetRequiredService<IUserSessionService>();
        var service = host.Services.GetRequiredService<IDeviceService>();
        var userDevices = (FakeUserDeviceRepository)host.Services.GetRequiredService<IUserDeviceRepository>();
        var devices = (FakeDeviceRepository)host.Services.GetRequiredService<IDeviceRepository>();
        var endpoints = host.Services.GetRequiredService<IDiscoveredDeviceEndpointRegistry>();
        var presence = host.Services.GetRequiredService<PasswordManagerLocal.Common.Backend.Abstractions.Sync.Presence.IDevicePresenceRegistry>();
        var transport = host.Services.GetRequiredService<FakeSyncTransportClientService>();
        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("device_online_status"));
        var userId = userSessions.GetUidFromToken(token);
        var remote = CreateRemoteDevice();
        devices.Seed(remote);
        await userDevices.AddAsync(CreateLink(userId, remote, true, false));

        endpoints.AddOrUpdate(new DiscoveredDeviceEndpoint
        {
            Host = "192.168.1.25",
            Port = 26688,
            TlsCertFingerprint = remote.TlsCertFingerprint
        });

        var beforeProbe = await service.GetUserDevicesAsync(token);
        Assert.IsFalse(beforeProbe.Single(item => item.DeviceId == remote.Id).IsOnline);
        Assert.AreEqual(0, transport.ProbeCalls);

        presence.RefreshAuthenticated(
            remote.TlsCertFingerprint,
            new DiscoveredDeviceEndpoint
            {
                Host = "192.168.1.25",
                Port = 26688,
                TlsCertFingerprint = remote.TlsCertFingerprint
            },
            PasswordManagerLocal.Common.Backend.Sync.Presence.DevicePresenceObservationSource.DirectProbe);
        var cachedOnline = await service.GetUserDevicesAsync(token);
        Assert.IsTrue(cachedOnline.Single(item => item.DeviceId == remote.Id).IsOnline);
        Assert.AreEqual(0, transport.ProbeCalls);

        presence.InvalidateAll("Arrange stale cached presence.");
        var cachedOffline = await service.GetUserDevicesAsync(token);
        Assert.IsFalse(cachedOffline.Single(item => item.DeviceId == remote.Id).IsOnline);
        Assert.AreEqual(0, transport.ProbeCalls);

        await service.SetUserDeviceSyncOnAsync(token, remote.Id, false);

        var syncDisabled = await service.GetUserDevicesAsync(token);
        Assert.IsFalse(syncDisabled.Single(item => item.DeviceId == remote.Id).IsOnline);
        Assert.AreEqual(0, transport.ProbeCalls);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task DeviceNames_AreTrimmedPersistedAndUniqueIgnoringCase()
    {
        using var host = new BackendTestHost();
        var auth = host.Services.GetRequiredService<IAuthService>();
        var userSessions = host.Services.GetRequiredService<IUserSessionService>();
        var service = host.Services.GetRequiredService<IDeviceService>();
        var userDevices = (FakeUserDeviceRepository)host.Services.GetRequiredService<IUserDeviceRepository>();
        var devices = (FakeDeviceRepository)host.Services.GetRequiredService<IDeviceRepository>();
        var identity = (FakeDeviceIdentityService)host.Services.GetRequiredService<IDeviceIdentityService>();
        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("device_names"));
        var userId = userSessions.GetUidFromToken(token);
        var remote = CreateRemoteDevice();
        devices.Seed(remote);
        await userDevices.AddAsync(CreateLink(userId, remote, true, false));
        await service.GetUserDevicesAsync(token);

        await service.SetLocalDeviceNameAsync(token, "  Main PC  ");
        await Assert.ThrowsAsync<InvalidInputException>(() => service.SetUserDeviceNameAsync(token, remote.Id, "main pc"));
        await service.SetUserDeviceNameAsync(token, remote.Id, "Phone");

        var result = await service.GetUserDevicesAsync(token);
        Assert.AreEqual("Main PC", result.Single(item => item.DeviceId == identity.LocalDeviceId).Name);
        Assert.AreEqual("Phone", result.Single(item => item.DeviceId == remote.Id).Name);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task DeviceName_CanReuseNameOwnedOnlyByDeletedStaleMetadata()
    {
        using var host = new BackendTestHost();
        var auth = host.Services.GetRequiredService<IAuthService>();
        var userSessions = host.Services.GetRequiredService<IUserSessionService>();
        var userDataReader = host.Services.GetRequiredService<IUserDataReaderService>();
        var userDataWriter = host.Services.GetRequiredService<IUserDataWriterService>();
        var service = host.Services.GetRequiredService<IDeviceService>();
        var userDevices = (FakeUserDeviceRepository)host.Services.GetRequiredService<IUserDeviceRepository>();
        var versionClock = host.Services.GetRequiredService<ISyncVersionClockService>();
        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("device_reuse_deleted_name"));
        var userId = userSessions.GetUidFromToken(token);
        var removedDevice = CreateRemoteDevice();
        await userDevices.AddAsync(CreateLink(userId, removedDevice, false, true));

        using (var bundle = await userDataReader.GetLoadAndVerifyUserDataBundleAsync(token))
        {
            var stale = new UserDeviceData
            {
                Id = removedDevice.Id,
                Name = "Reusable device name",
                LinkedAt = DateTimeOffset.UtcNow.AddDays(-2),
                LastUpdatedAt = DateTimeOffset.UtcNow.AddDays(-1),
                Version = versionClock.Next()
            };
            stale.GenerateIntegrityHash();
            bundle.UserDevicesData.Devices.Add(stale);
            await userDataWriter.UpdateUserDataBundleAsync(bundle, token, UserDataBlobKind.Devices, false);
        }

        await service.SetLocalDeviceNameAsync(token, "Reusable device name");

        var result = await service.GetUserDevicesAsync(token);
        Assert.AreEqual("Reusable device name", result.Single(item => item.IsCurrentDevice).Name);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task SetUserDeviceSyncOn_DisablingRemovesIdleCachedIdentity_EnablingQueuesCatchUp()
    {
        using var host = new BackendTestHost();
        var auth = host.Services.GetRequiredService<IAuthService>();
        var userSessions = host.Services.GetRequiredService<IUserSessionService>();
        var service = host.Services.GetRequiredService<IDeviceService>();
        var userDevices = (FakeUserDeviceRepository)host.Services.GetRequiredService<IUserDeviceRepository>();
        var devices = (FakeDeviceRepository)host.Services.GetRequiredService<IDeviceRepository>();
        var queue = host.Services.GetRequiredService<FakeSyncQueueService>();
        var syncIdentities = (FakeSyncDeviceIdentityService)host.Services.GetRequiredService<ISyncDeviceIdentityService>();
        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("remote_sync_toggle"));
        var userId = userSessions.GetUidFromToken(token);
        var remote = CreateRemoteDevice();
        devices.Seed(remote);
        await userDevices.AddAsync(CreateLink(userId, remote, true, false));
        syncIdentities.TryAdd(remote);

        await service.SetUserDeviceSyncOnAsync(token, remote.Id, false);

        var disabled = await userDevices.GetAsync(userId, remote.Id);
        Assert.IsNotNull(disabled);
        Assert.IsFalse(disabled.IsSyncOn);
        Assert.IsFalse(syncIdentities.ContainsId(remote.Id));
        Assert.IsTrue(queue.EnqueuedItems.Any(item => item.ModelType == SyncModelType.UserDevice));

        await service.SetUserDeviceSyncOnAsync(token, remote.Id, true);

        var enabled = await userDevices.GetAsync(userId, remote.Id);
        Assert.IsNotNull(enabled);
        Assert.IsTrue(enabled.IsSyncOn);
        Assert.IsTrue(queue.UserCatchUpRequests.Contains((userId, remote.Id)));
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task UnblockUserDevice_ClearsSecurityStateAndQueuesUpdate()
    {
        using var host = new BackendTestHost();
        var auth = host.Services.GetRequiredService<IAuthService>();
        var userSessions = host.Services.GetRequiredService<IUserSessionService>();
        var service = host.Services.GetRequiredService<IDeviceService>();
        var userDevices = (FakeUserDeviceRepository)host.Services.GetRequiredService<IUserDeviceRepository>();
        var devices = (FakeDeviceRepository)host.Services.GetRequiredService<IDeviceRepository>();
        var queue = host.Services.GetRequiredService<FakeSyncQueueService>();
        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("unblock_device"));
        var userId = userSessions.GetUidFromToken(token);
        var remote = CreateRemoteDevice();
        remote.IsBlocked = true;
        remote.BlockedReason = "tampered payload";
        remote.BlockedAt = DateTimeOffset.UtcNow;
        remote.InvalidSyncAttemptCount = 5;
        remote.LastInvalidSyncAttemptAt = DateTimeOffset.UtcNow;
        remote.GenerateIntegrityHash();
        devices.Seed(remote);
        await userDevices.AddAsync(CreateLink(userId, remote, true, false));

        await service.UnblockUserDeviceAsync(token, remote.Id);

        Assert.IsFalse(remote.IsBlocked);
        Assert.IsNull(remote.BlockedReason);
        Assert.IsNull(remote.BlockedAt);
        Assert.AreEqual(0, remote.InvalidSyncAttemptCount);
        Assert.IsNull(remote.LastInvalidSyncAttemptAt);
        Assert.IsTrue(queue.EnqueuedItems.Any(item =>
            item.ModelId == remote.Id &&
            item.ModelType == SyncModelType.Device &&
            item.ChangeType == SyncChangeType.Updated));
        remote.VerifyIntegrity();
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task DisconnectUserDevice_WrongPasswordDoesNotModifyLink_CorrectPasswordDeletesIt()
    {
        using var host = new BackendTestHost();
        var auth = host.Services.GetRequiredService<IAuthService>();
        var userSessions = host.Services.GetRequiredService<IUserSessionService>();
        var userDataReader = host.Services.GetRequiredService<IUserDataReaderService>();
        var service = host.Services.GetRequiredService<IDeviceService>();
        var userDevices = (FakeUserDeviceRepository)host.Services.GetRequiredService<IUserDeviceRepository>();
        var devices = (FakeDeviceRepository)host.Services.GetRequiredService<IDeviceRepository>();
        var membership = host.Services.GetRequiredService<IUserMembershipAuthorizationService>();
        var membershipRows = host.Services.GetRequiredService<IUserMembershipAuthorizationRepository>();
        var cutoffs = host.Services.GetRequiredService<IUserOriginRemovalCutoffRepository>();
        var userRepository = host.Services.GetRequiredService<IUserRepository>();
        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("disconnect_device"));
        var userId = userSessions.GetUidFromToken(token);
        var remote = CreateRemoteDevice();
        var remoteOrigin = Guid.NewGuid();
        devices.Seed(remote);
        await userDevices.AddAsync(CreateLink(userId, remote, true, false));
        var canonical = await userRepository.GetByIdAsync(userId) ?? throw new AssertFailedException("Registered user missing.");
        var addition = UserControlOperationEnvelopeUtil.CreateDeviceAdditionPayload(
            userId, canonical.KeyEpoch, canonical.MembershipEpoch, remote.Id, remoteOrigin,
            remote.SignPublicKey, remote.PublicKey, remote.TlsCertFingerprint, remote.DeviceType);
        await membership.AuthorizeAdditionAsync(addition, Guid.NewGuid(), RandomNumberGenerator.GetBytes(32), DateTimeOffset.UtcNow);
        canonical.MembershipEpoch = addition.ResultingMembershipEpoch;
        canonical.GenerateIntegrityHash();
        userRepository.Update(canonical);
        var controlStates = host.Services.GetRequiredService<IUserControlStateRepository>();
        var control = await controlStates.GetAsync(userId) ?? throw new AssertFailedException("Registered control state missing.");
        control.AppliedMembershipEpoch = canonical.MembershipEpoch;
        controlStates.Update(control);
        await service.GetUserDevicesAsync(token);

        await Assert.ThrowsAsync<InvalidInputException>(() =>
            service.DisconnectUserDeviceAsync(token, remote.Id, Encoding.UTF8.GetBytes("WrongPassword123!")));

        var unchanged = await userDevices.GetAsync(userId, remote.Id);
        Assert.IsNotNull(unchanged);
        Assert.IsFalse(unchanged.IsDeleted);

        var removal = await service.DisconnectUserDeviceAsync(token, remote.Id, Encoding.UTF8.GetBytes("P@ssw0rd12345678"));

        var deleted = await userDevices.GetAsync(userId, remote.Id);
        Assert.IsNotNull(deleted);
        Assert.IsTrue(deleted.IsDeleted);
        Assert.IsFalse(deleted.IsSyncOn);
        Assert.IsNotNull(deleted.DeletedAt);
        Assert.IsTrue(removal.Removed);
        Assert.IsTrue(removal.MayContainUnobservedChanges);
        Assert.AreNotEqual(Guid.Empty, removal.OperationId);
        Assert.AreEqual(3L, removal.ResultingMembershipEpoch);
        var endedAuthorization = (await membershipRows.ListForUserAsync(userId)).Single(row => row.DeviceId == remote.Id && row.OriginInstanceId == remoteOrigin);
        Assert.IsFalse(endedAuthorization.IsActive);
        Assert.IsNotNull(endedAuthorization.RemovalOperationId);
        Assert.IsNotEmpty(await cutoffs.ListForOriginAsync(userId, remote.Id, remoteOrigin));
        var bundle = await userDataReader.GetLoadAndVerifyUserDataBundleAsync(token);
        Assert.IsFalse(bundle.UserDevicesData.Devices.Any(device => device.Id == remote.Id));
        Assert.IsTrue(bundle.UserDevicesData.DeletedDevices.Any(device => device.Id == remote.Id));
        var remaining = await service.GetUserDevicesAsync(token);
        Assert.IsFalse(remaining.Any(item => item.DeviceId == remote.Id));
    }


    private static Device CreateRemoteDevice()
    {
        var device = new Device
        {
            Id = Guid.NewGuid(),
            PublicKey = Enumerable.Repeat((byte)1, 32).ToArray(),
            SignPublicKey = Guid.NewGuid().ToByteArray().Concat(Guid.NewGuid().ToByteArray()).ToArray(),
            TlsCertFingerprint = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
            DeviceType = DeviceType.AndroidMobile,
            IsTrusted = true,
            LastSeen = DateTime.UtcNow,
            LastSync = DateTime.UtcNow
        };
        device.GenerateIntegrityHash();
        return device;
    }


    private static UserDevice CreateLink(Guid userId, Device device, bool isSyncOn, bool isDeleted)
    {
        var link = new UserDevice
        {
            UserId = userId,
            DeviceId = device.Id,
            Device = device,
            IsSyncOn = isSyncOn,
            IsDeleted = isDeleted,
            DeletedAt = isDeleted ? DateTimeOffset.UtcNow : null,
            LastModifiedAt = DateTimeOffset.UtcNow
        };
        link.GenerateIntegrityHash();
        return link;
    }

}
