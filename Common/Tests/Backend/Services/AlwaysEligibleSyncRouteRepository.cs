using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;

using PasswordManagerLocal.Common.Backend.Internal.Revocation;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

internal sealed class AlwaysEligibleSyncRouteRepository : ISyncRouteRepository
{
    public Task<bool> IsEligibleAsync(Guid userId, Guid remoteDeviceId, CancellationToken ct = default) =>
        Task.FromResult(true);


    public Task<bool> HasAnyEligibleAsync(
        IReadOnlyCollection<Guid> userIds,
        Guid remoteDeviceId,
        CancellationToken ct = default) => Task.FromResult(true);


    public Task<IReadOnlyList<Guid>> ListEligibleUserIdsAsync(
        IReadOnlyCollection<Guid> userIds,
        Guid remoteDeviceId,
        CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Guid>>(userIds.ToArray());


    public Task<IReadOnlyList<Guid>> ListAllEligibleUserIdsAsync(
        Guid remoteDeviceId,
        CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Guid>>(Array.Empty<Guid>());


    public Task<bool> HasEligibleUserForDeviceAsync(Guid deviceId, CancellationToken ct = default) =>
        Task.FromResult(true);
}
