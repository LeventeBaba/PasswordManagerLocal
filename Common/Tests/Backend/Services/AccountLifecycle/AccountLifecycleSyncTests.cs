using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Sync.Snapshots;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Text;
using PasswordManagerLocal.Common.Tests.TestInfrastructure.Sync;
using PasswordManagerLocal.Common.Core.Exceptions;
using PasswordManagerLocal.Common.Core.Requests.Authentication;
using static PasswordManagerLocal.Common.Tests.TestInfrastructure.Sync.SyncScenarioAssertions;
using static PasswordManagerLocal.Common.Tests.TestInfrastructure.Sync.SyncScenarioDriver;

namespace PasswordManagerLocal.Common.Tests.Backend.Services.AccountLifecycle;

[TestClass]
[DoNotParallelize]
public sealed class AccountLifecycleSyncTests
{
    public TestContext TestContext { get; set; } = null!;

    private SyncScenarioDriver? _sync;

    private SyncScenarioDriver Sync => _sync ??= new(TestContext);

    private const string LifecycleCredentialName = "Original device credential";

    [TestMethod]
    [Timeout(ThreeDeviceTestTimeoutMilliseconds)]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    [TestCategory("EndToEnd")]
    public async Task UsernameChange_OldUsernameFailsAndNewUsernameWorksOnAllThreeDevices()
    {
        await using var setup = await Sync.CreateThreeDeviceSetupAsync();
        await Sync.SynchronizeThirdMembershipAsync(setup);
        var userId = GetLifecycleUserId(setup);
        var newUsername = setup.Username + "new";
        await setup.NewDevice.Endpoints.LogoutAsync(setup.NewDeviceToken);

        await setup.Original.Endpoints.ChangeUsernameAsync(setup.OriginalToken, newUsername);
        var renamedIdentity = await setup.Original.GetOnlyLoginIdentityAsync();

        foreach (var peer in new[] { setup.Middle, setup.NewDevice })
        {
            await Sync.SynchronizeOneWayUntilAsync(
                setup.Original, peer,
                $"device {peer.Identity.LocalDeviceId:N} receives the renamed login identity",
                async () =>
                {
                    var identity = await peer.GetOnlyLoginIdentityAsync();
                    return identity.Status == UserLoginIdentityStatus.Active &&
                        identity.UsernameHash.SequenceEqual(renamedIdentity.UsernameHash) &&
                        identity.UsernameSalt.SequenceEqual(renamedIdentity.UsernameSalt);
                });
        }

        await setup.Original.Endpoints.LogoutAsync(setup.OriginalToken);
        await setup.Middle.Endpoints.LogoutAsync(setup.MiddleToken);
        foreach (var host in setup.Hosts)
        {
            await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() =>
                host.Endpoints.LoginAsync(host.CreateLoginRequest(setup.Username)));
            await AssertLifecycleLoginAsync(host, userId, host.CreateLoginRequest(newUsername));
        }
    }


    [TestMethod]
    [Timeout(ThreeDeviceTestTimeoutMilliseconds)]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    [TestCategory("EndToEnd")]
    public async Task MasterPasswordChange_OldPasswordFailsAndNewPasswordWorksOnAllThreeDevices()
    {
        await using var setup = await Sync.CreateThreeDeviceSetupAsync();
        await Sync.SynchronizeThirdMembershipAsync(setup);
        var userId = GetLifecycleUserId(setup);
        const string newPassword = "N3wMasterP@ssword1234";
        await setup.NewDevice.Endpoints.LogoutAsync(setup.NewDeviceToken);

        await setup.Original.Endpoints.ChangeMasterPasswordAsync(new MasterPasswordChangeRequest
        {
            Token = setup.OriginalToken,
            Password = setup.Original.CreateLoginRequest(setup.Username).Password,
            NewPassword = Encoding.UTF8.GetBytes(newPassword)
        });

        Guid rotationOperationId;
        using (var scope = setup.Original.Services.CreateScope())
        {
            var operations = scope.ServiceProvider.GetRequiredService<IUserControlOperationRepository>();
            rotationOperationId = (await operations.ListForUserAsync(userId))
                .Single(operation => operation.OperationType == UserControlOperationType.KeyEpochReplacement &&
                                     operation.Status == UserControlOperationStatus.Applied)
                .OperationId;
        }

        foreach (var peer in new[] { setup.Middle, setup.NewDevice })
        {
            await Sync.SynchronizeOneWayUntilAsync(
                setup.Original, peer,
                $"device {peer.Identity.LocalDeviceId:N} applies the signed password rotation",
                () => HasAppliedLifecycleOperationAsync(peer, rotationOperationId, UserControlOperationType.KeyEpochReplacement));
        }

        await AssertSessionInvalidatedAsync(
            setup.Middle, setup.MiddleToken, AuthSessionInvalidationReason.ProfilePasswordChanged);

        // Deliver a new-epoch edit while the third device is signed out so its first login
        // must merge a canonical change while publication still requires keyed verification.
        setup.Original.Transport.Disconnect();
        setup.Middle.Transport.Disconnect();
        setup.NewDevice.Transport.Disconnect();
        const string rotatedCredential = "Credential added after rotation";
        var rotatedSecret = Encoding.UTF8.GetBytes("post-rotation-secret");
        await AddPasswordAsync(setup.Original, setup.OriginalToken, rotatedCredential, rotatedSecret);
        var delta = await BuildLatestUserDeltaAsync(setup.Original, setup.NewDevice, userId);
        using (var scope = setup.NewDevice.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            var receipt = (await services.GetRequiredService<IIncomingDeltaApplierService>().ApplyAsync(delta))
                .UserSnapshotReceipt;
            Assert.IsNotNull(receipt);
            Assert.IsTrue(receipt.State is UserSnapshotReceiptState.StoredPending or UserSnapshotReceiptState.ReplacedOlderPending);
            Assert.IsTrue((await services.GetRequiredService<IUserSyncFaultRepository>().ListActiveForUserAsync(userId))
                .Any(fault => fault.Kind == UserSyncFaultKind.CanonicalKeyVerificationPending && fault.BlocksPublishing));
        }

        await setup.Original.Endpoints.LogoutAsync(setup.OriginalToken);
        foreach (var host in setup.Hosts)
        {
            var token = await AssertRotatedPasswordLoginAsync(host, userId, setup.Username, newPassword);
            if (ReferenceEquals(host, setup.NewDevice))
                await AssertPasswordSecretAsync(host, token, rotatedCredential, rotatedSecret);
        }
    }


    [TestMethod]
    [Timeout(ThreeDeviceTestTimeoutMilliseconds)]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    [TestCategory("EndToEnd")]
    public async Task AccountDeletion_InvalidatesLocalAndRemoteSessions_AndRelaysToSignedOutDevice()
    {
        await using var setup = await Sync.CreateThreeDeviceSetupAsync();
        await Sync.SynchronizeThirdMembershipAsync(setup);
        var userId = GetLifecycleUserId(setup);
        await setup.NewDevice.Endpoints.LogoutAsync(setup.NewDeviceToken);

        // Keep the signed-out peer offline until the middle device has applied deletion.
        setup.Original.Transport.Disconnect();
        setup.Original.ConnectTo(setup.Middle);
        setup.Middle.Transport.Disconnect();
        setup.Middle.ConnectTo(setup.Original);
        setup.NewDevice.Transport.Disconnect();

        await Assert.ThrowsExactlyAsync<InvalidInputException>(() =>
            setup.Original.Endpoints.DeleteUserAccountAsync(
                setup.OriginalToken, Encoding.UTF8.GetBytes("WrongMasterPassword123!")));
        Assert.IsNull(await GetLifecycleDeletionBarrierAsync(setup.Original, userId));
        await AssertPasswordSecretAsync(
            setup.Original, setup.OriginalToken, LifecycleCredentialName, Encoding.UTF8.GetBytes("original-device-secret"));

        await setup.Original.Endpoints.DeleteUserAccountAsync(
            setup.OriginalToken, setup.Original.CreateLoginRequest(setup.Username).Password);
        var deletion = await GetLifecycleDeletionBarrierAsync(setup.Original, userId)
            ?? throw new AssertFailedException("Local deletion did not persist its signed deletion barrier.");
        await AssertSessionInvalidatedAsync(
            setup.Original, setup.OriginalToken, AuthSessionInvalidationReason.ProfileRemoved);
        await AssertAccountDeletedAsync(setup.Original, userId, setup.Username, deletion.DeletionOperationId);

        await Sync.SynchronizeOneWayUntilAsync(
            setup.Original, setup.Middle,
            "the signed-in peer applies the signed account deletion",
            () => HasAppliedLifecycleOperationAsync(
                setup.Middle, deletion.DeletionOperationId, UserControlOperationType.AccountDeletion));
        await AssertSessionInvalidatedAsync(
            setup.Middle, setup.MiddleToken, AuthSessionInvalidationReason.ProfileRemoved);
        await AssertAccountDeletedAsync(setup.Middle, userId, setup.Username, deletion.DeletionOperationId);
        Assert.IsNull(await GetLifecycleDeletionBarrierAsync(setup.NewDevice, userId));

        setup.Middle.ConnectTo(setup.NewDevice);
        setup.NewDevice.ConnectTo(setup.Middle);
        await Sync.SynchronizeOneWayUntilAsync(
            setup.Middle, setup.NewDevice,
            "the deleted middle device relays the deletion to the signed-out peer",
            () => HasAppliedLifecycleOperationAsync(
                setup.NewDevice, deletion.DeletionOperationId, UserControlOperationType.AccountDeletion));
        await AssertAccountDeletedAsync(setup.NewDevice, userId, setup.Username, deletion.DeletionOperationId);

        await using var restarted = await setup.NewDevice.RestartAsync();
        await AssertAccountDeletedAsync(restarted, userId, setup.Username, deletion.DeletionOperationId);
    }


    private static async Task<Guid> AssertLifecycleLoginAsync(ProductionSyncTestHost host, Guid userId, LoginRequest request)
    {
        var token = await host.Endpoints.LoginAsync(request);
        Assert.AreEqual(userId, host.Services.GetRequiredService<ITokenService>().GetUidOrThrow(token));
        Assert.AreEqual(request.Username, (await host.Endpoints.GetUserProfileInfoAsync(token)).Username);
        await AssertPasswordSecretAsync(
            host, token, LifecycleCredentialName, Encoding.UTF8.GetBytes("original-device-secret"));
        return token;
    }


    private static async Task<Guid> AssertRotatedPasswordLoginAsync(
        ProductionSyncTestHost host, Guid userId, string username, string newPassword)
    {
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() =>
            host.Endpoints.LoginAsync(host.CreateLoginRequest(username)));
        var request = host.CreateLoginRequest(username);
        request.Password = Encoding.UTF8.GetBytes(newPassword);
        return await AssertLifecycleLoginAsync(host, userId, request);
    }


    private static async Task<DeletedUserBarrier?> GetLifecycleDeletionBarrierAsync(ProductionSyncTestHost host, Guid userId)
    {
        using var scope = host.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IDeletedUserBarrierRepository>().GetAsync(userId);
    }


    private static async Task AssertAccountDeletedAsync(
        ProductionSyncTestHost host, Guid userId, string username, Guid deletionOperationId)
    {
        using var scope = host.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        var barriers = scope.ServiceProvider.GetRequiredService<IDeletedUserBarrierRepository>();
        Assert.IsFalse(await users.ExistsAsync(userId));
        var barrier = await barriers.GetAsync(userId)
            ?? throw new AssertFailedException($"Device {host.Identity.LocalDeviceId:N} has no durable deletion barrier.");
        Assert.AreEqual(deletionOperationId, barrier.DeletionOperationId);
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() =>
            host.Endpoints.LoginAsync(host.CreateLoginRequest(username)));
    }
}
