using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Models;

namespace PasswordManagerLocal.Common.Backend.Internal.Sync;

internal sealed class PendingSyncQueueCleanup(
    ISyncQueueRepository queue,
    IUserDeviceRepository userDevices,
    ISyncRouteRepository routes)
{
    public async Task RemoveForUserToDeviceAsync(Guid userId, Guid targetDeviceId, CancellationToken ct)
    {
        foreach (var queueItem in await queue.ListPendingForDeviceWithItemsAsync(targetDeviceId, ct))
        {
            if (queueItem.SyncItem is { } item &&
                await IsSyncItemOnlyForRemovedUserOrRouteAsync(item, userId, targetDeviceId, ct))
                queue.Delete(queueItem);
        }
    }


    private async Task<bool> IsSyncItemOnlyForRemovedUserOrRouteAsync(SyncItem item, Guid removedUserId, Guid targetDeviceId, CancellationToken ct)
    {
        if (item.ModelType == SyncModelType.User)
            return item.ModelId == removedUserId;

        if (item.ModelType == SyncModelType.UserDevice)
        {
            var link = await userDevices.GetByModelIdAsync(item.ModelId, ct);
            return link?.UserId == removedUserId;
        }

        if (item.ModelType == SyncModelType.Device)
        {
            var links = await userDevices.ListByDeviceAsync(item.ModelId, ct);
            if (links.All(link => link.UserId != removedUserId))
                return false;

            return !await AnyOtherUserCanStillSyncToTargetAsync(
                links.Where(link => !link.IsDeleted && link.IsSyncOn).Select(link => link.UserId),
                removedUserId,
                targetDeviceId,
                ct);
        }

        return false;
    }


    private Task<bool> AnyOtherUserCanStillSyncToTargetAsync(
        IEnumerable<Guid> userIds,
        Guid removedUserId,
        Guid targetDeviceId,
        CancellationToken ct)
    {
        var candidateUserIds = userIds
            .Where(id => id != Guid.Empty && id != removedUserId)
            .Distinct()
            .ToArray();
        return routes.HasAnyEligibleAsync(candidateUserIds, targetDeviceId, ct);
    }
}
