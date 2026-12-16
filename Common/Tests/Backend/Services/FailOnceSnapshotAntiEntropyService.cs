using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;

using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Internal.Revocation;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

internal sealed class FailOnceSnapshotAntiEntropyService(int failOnBuild = 1) : IUserSnapshotAntiEntropyService
{
    private int _builds;
    public Task<UserSnapshotInventoryExchangeRequest> BuildInventoryAsync(Guid peerDeviceId, CancellationToken ct = default)
    {
        if (Interlocked.Increment(ref _builds) == failOnBuild)
            throw new InvalidDataException("Injected inventory failure");
        return Task.FromResult(new UserSnapshotInventoryExchangeRequest());
    }


    public Task<UserSnapshotInventoryExchangeReply> BuildInventoryReplyAsync(Guid peerDeviceId,
        UserSnapshotInventoryExchangeRequest remoteInventory, CancellationToken ct = default) =>
        Task.FromResult(new UserSnapshotInventoryExchangeReply());


    public IReadOnlyList<UserSnapshotRequest> FindMissingSnapshots(UserSnapshotInventoryExchangeRequest localInventory,
        IEnumerable<UserSnapshotUserInventory> remoteInventory, Guid? authenticatedPeerId = null) => [];


    public Task<IReadOnlyList<NetworkDelta>> BuildRequestedSnapshotDeltasAsync(Guid peerDeviceId,
        IEnumerable<UserSnapshotRequest> requests, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<NetworkDelta>>([]);
}
