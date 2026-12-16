using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;

namespace PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Delivery;

public sealed class FakeSyncQueueWriterService : ISyncQueueWriterService
{
    public List<SyncItem> EnqueuedItems { get; } = [];
    public List<IReadOnlyCollection<Guid>> ExcludedDeviceIds { get; } = [];

    public Task EnqueueAsync(
        SyncItem item,
        long changedAtTs,
        IReadOnlyCollection<Guid> excludedDeviceIds,
        bool touchLocalSyncState,
        bool activateTargets,
        CancellationToken ct = default)
    {
        item.ChangedAtTs = changedAtTs;
        EnqueuedItems.Add(item);
        ExcludedDeviceIds.Add(excludedDeviceIds.ToArray());
        return Task.CompletedTask;
    }


    public Task EnqueueForDeviceAsync(SyncItem item, Guid targetDeviceId, CancellationToken ct = default)
    {
        EnqueuedItems.Add(item);
        return Task.CompletedTask;
    }
}
