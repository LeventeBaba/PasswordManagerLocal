using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSec.Cryptography;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Persistence;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

internal sealed class ControlRouteReadHook(ISyncRouteRepository inner, Func<Task> afterRead) : ISyncRouteRepository
{
    public async Task<IReadOnlyList<Guid>> ListAllControlEligibleUserIdsAsync(Guid remoteDeviceId, CancellationToken ct = default)
    {
        var result = await inner.ListAllControlEligibleUserIdsAsync(remoteDeviceId, ct);
        await afterRead();
        return result;
    }


    public Task<bool> IsEligibleAsync(Guid userId, Guid remoteDeviceId, CancellationToken ct = default) =>
        inner.IsEligibleAsync(userId, remoteDeviceId, ct);


    public Task<bool> HasAnyEligibleAsync(IReadOnlyCollection<Guid> userIds, Guid remoteDeviceId, CancellationToken ct = default) =>
        inner.HasAnyEligibleAsync(userIds, remoteDeviceId, ct);


    public Task<IReadOnlyList<Guid>> ListEligibleUserIdsAsync(IReadOnlyCollection<Guid> userIds, Guid remoteDeviceId, CancellationToken ct = default) =>
        inner.ListEligibleUserIdsAsync(userIds, remoteDeviceId, ct);


    public Task<IReadOnlyList<Guid>> ListAllEligibleUserIdsAsync(Guid remoteDeviceId, CancellationToken ct = default) =>
        inner.ListAllEligibleUserIdsAsync(remoteDeviceId, ct);


    public Task<bool> HasEligibleUserForDeviceAsync(Guid deviceId, CancellationToken ct = default) =>
        inner.HasEligibleUserForDeviceAsync(deviceId, ct);
}
