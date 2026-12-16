using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.TestInfrastructure;

internal static class EnrollmentIntegrationTestSupport
{
    internal const int TestTimeoutMilliseconds = 60_000;

    internal static readonly TimeSpan EnrollmentStepTimeout = TimeSpan.FromSeconds(15);

    internal static async Task AssertNoImportedProfileAsync(
        ProductionEnrollmentTestHost target, Guid userId, Guid sourceDeviceId,
        DeviceEnrollmentState expectedState = DeviceEnrollmentState.Waiting)
    {
        Assert.AreEqual(0, (await GetUserIdsAsync(target)).Count);
        Assert.AreEqual(expectedState, (await target.Endpoints.GetDeviceEnrollmentStatusAsync()).State);
        using var scope = target.Services.CreateScope();
        var services = scope.ServiceProvider;
        Assert.IsNull(await services.GetRequiredService<IDeviceRepository>().GetDetachedByIdAsync(sourceDeviceId));
        Assert.IsNull(await services.GetRequiredService<IUserCanonicalCheckpointRepository>().GetAsync(userId));
        Assert.AreEqual(0, (await services.GetRequiredService<IUserControlOperationRepository>().ListForUserAsync(userId)).Count);
        Assert.AreEqual(0, (await services.GetRequiredService<IUserMembershipAuthorizationRepository>().ListForUserAsync(userId)).Count);
    }


    internal static void Connect(
        ProductionEnrollmentTestHost source,
        ProductionEnrollmentTestHost target)
    {
        source.ConnectEnrollmentTransportTo(target);
    }


    internal static async Task<DeviceEnrollmentCommit> GetOnlyEnrollmentCommitAsync(
        ProductionEnrollmentTestHost host)
    {
        var commits = await GetEnrollmentCommitsAsync(host);
        Assert.AreEqual(1, commits.Count);
        return commits[0];
    }


    internal static async Task<IReadOnlyList<DeviceEnrollmentCommit>> GetEnrollmentCommitsAsync(
        ProductionEnrollmentTestHost host)
    {
        using var scope = host.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        var userIds = await users.ListUserIdsAsync();
        Assert.AreEqual(1, userIds.Count);
        return await scope.ServiceProvider
            .GetRequiredService<IDeviceEnrollmentCommitRepository>()
            .ListForUserAsync(userIds[0]);
    }


    internal static async Task<User> GetOnlyUserAsync(
        ProductionEnrollmentTestHost host)
    {
        using var scope = host.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        var userIds = await users.ListUserIdsAsync();
        Assert.AreEqual(1, userIds.Count);
        return await users.GetByIdAsync(userIds[0])
            ?? throw new AssertFailedException("The expected canonical user could not be loaded.");
    }


    internal static async Task<IReadOnlyList<Guid>> GetUserIdsAsync(
        ProductionEnrollmentTestHost host)
    {
        using var scope = host.Services.CreateScope();
        return await scope.ServiceProvider
            .GetRequiredService<IUserRepository>()
            .ListUserIdsAsync();
    }
}
