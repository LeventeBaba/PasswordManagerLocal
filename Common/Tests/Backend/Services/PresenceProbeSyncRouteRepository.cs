using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Security.Cryptography;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

internal sealed class PresenceProbeSyncRouteRepository : ISyncRouteRepository
{
    public Task<bool> IsEligibleAsync(Guid userId, Guid remoteDeviceId, CancellationToken ct = default) =>
        Task.FromResult(userId != Guid.Empty && remoteDeviceId != Guid.Empty);


    public Task<bool> HasAnyEligibleAsync(IReadOnlyCollection<Guid> userIds, Guid remoteDeviceId, CancellationToken ct = default) =>
        Task.FromResult(userIds.Count != 0 && remoteDeviceId != Guid.Empty);


    public Task<IReadOnlyList<Guid>> ListEligibleUserIdsAsync(IReadOnlyCollection<Guid> userIds, Guid remoteDeviceId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Guid>>(remoteDeviceId == Guid.Empty ? [] : userIds.Where(id => id != Guid.Empty).Distinct().ToArray());


    public Task<IReadOnlyList<Guid>> ListAllEligibleUserIdsAsync(Guid remoteDeviceId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Guid>>(remoteDeviceId == Guid.Empty ? [] : [Guid.NewGuid()]);


    public Task<bool> HasEligibleUserForDeviceAsync(Guid deviceId, CancellationToken ct = default) =>
        Task.FromResult(deviceId != Guid.Empty);
}
