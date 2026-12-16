using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Internal.Sync;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Tests.Fakes.Devices;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Delivery;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

[TestClass]
public sealed class PendingSyncQueueCleanupTests
{
    [TestMethod]
    public async Task RemoveForUserToDevice_RemovesUserItemsAndRetainsDeviceWithAnotherRoute()
    {
        var disconnectedUserId = Guid.NewGuid();
        var remainingUserId = Guid.NewGuid();
        var targetDeviceId = Guid.NewGuid();
        var sharedDeviceId = Guid.NewGuid();
        var unsharedDeviceId = Guid.NewGuid();
        var userDevices = new FakeUserDeviceRepository();
        var localUsers = new FakeLocalUserDeviceRepository();
        var queue = new FakeSyncQueueRepository();
        var cleanup = new PendingSyncQueueCleanup(queue, userDevices, new FakeSyncRouteRepository(userDevices, localUsers));

        await localUsers.AddAsync(new LocalUserDevice { UserId = remainingUserId, IsSyncOn = true });
        await userDevices.AddAsync(new UserDevice { UserId = remainingUserId, DeviceId = targetDeviceId });
        await userDevices.AddAsync(new UserDevice { UserId = remainingUserId, DeviceId = sharedDeviceId });
        await userDevices.AddAsync(new UserDevice { UserId = disconnectedUserId, DeviceId = sharedDeviceId });
        await userDevices.AddAsync(new UserDevice { UserId = disconnectedUserId, DeviceId = unsharedDeviceId });

        var shared = CreateQueueItem(targetDeviceId, SyncModelType.Device, sharedDeviceId);
        var unshared = CreateQueueItem(targetDeviceId, SyncModelType.Device, unsharedDeviceId);
        var user = CreateQueueItem(targetDeviceId, SyncModelType.User, disconnectedUserId);
        var link = CreateQueueItem(targetDeviceId, SyncModelType.UserDevice,
            SyncIdentityUtil.BuildUserDeviceModelId(disconnectedUserId, sharedDeviceId));
        var unrelatedTarget = CreateQueueItem(Guid.NewGuid(), SyncModelType.User, disconnectedUserId);
        queue.Seed(shared, unshared, user, link, unrelatedTarget);

        await cleanup.RemoveForUserToDeviceAsync(disconnectedUserId, targetDeviceId, CancellationToken.None);

        CollectionAssert.AreEquivalent(
            new[] { shared.Id, unrelatedTarget.Id },
            queue.Items.Select(item => item.Id).ToArray());
    }


    private static SyncQueueItem CreateQueueItem(Guid targetDeviceId, SyncModelType modelType, Guid modelId)
    {
        var item = new SyncItem { ModelType = modelType, ModelId = modelId, ChangeType = SyncChangeType.Updated };
        return new SyncQueueItem { DeviceId = targetDeviceId, SyncItem = item, SyncItemId = item.Id };
    }
}
