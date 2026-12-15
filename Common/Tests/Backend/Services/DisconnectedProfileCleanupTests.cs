using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Sync.ControlOperations;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using PasswordManagerLocal.Common.Contracts.Exceptions.Devices;
using PasswordManagerLocal.Common.Contracts.Requests.Passwords;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

[TestClass]
[DoNotParallelize]
public sealed class DisconnectedProfileCleanupTests
{
    [TestMethod]
    [TestCategory("Recovery")]
    [TestCategory("DeviceRemoval")]
    [TestCategory("EnrollmentSecurity")]
    [Timeout(180_000)]
    public async Task SignedRemoval_ErasesOnlyLocalCopyAndRetainsAuthorityAndReceipts()
    {
        await using var source = await ProductionSyncTestHost.CreateAsync();
        await using var target = await ProductionSyncTestHost.CreateAsync();
        var token = await source.Endpoints.RegisterAsync(source.CreateRegistrationRequest("disconnect_target"));
        source.ConnectTo(target); target.ConnectTo(source);
        await source.EnableSyncAsync(token);
        var code = await target.Endpoints.StartDeviceEnrollmentAsync();
        await source.Endpoints.AddDeviceByCodeAsync(token, code.Code);
        var targetToken = await target.Endpoints.LoginAsync(target.CreateLoginRequest("disconnect_target"));
        var userId = (await target.Endpoints.GetUserProfileInfoAsync(targetToken)).UId;
        var otherToken = await target.Endpoints.RegisterAsync(target.CreateRegistrationRequest("other_local_profile"));
        var otherId = (await target.Endpoints.GetUserProfileInfoAsync(otherToken)).UId;
        var originalDevice = target.Identity.LocalDeviceId;
        var originalOrigin = target.Identity.OriginInstanceId;
        var removal = await source.Endpoints.DisconnectUserDeviceAsync(token, target.Identity.LocalDeviceId, Password());
        Assert.IsTrue(removal.OperationId.HasValue, "A successful device removal must create a signed control operation.");
        var removalOperationId = removal.OperationId.Value;
        UserControlOperationEnvelope operation;
        using (var scope = source.Services.CreateScope())
            operation = UserControlOperationEnvelopeUtil.Deserialize((await scope.ServiceProvider.GetRequiredService<IUserControlOperationRepository>()
                .GetByIdAsync(removalOperationId))!.EnvelopePayload);
        // Local erasure must retain even uncertain original fork evidence;
        // an ordinary signed removal does not necessarily embed that evidence itself.
        byte[] retainedOriginal; byte[] retainedCompeting;
        using (var scope = target.Services.CreateScope())
        {
            var snapshots = scope.ServiceProvider.GetRequiredService<IUserSyncSnapshotRepository>();
            var row = (await snapshots.ListForUserAsync(userId)).First();
            retainedOriginal = row.EnvelopePayload.ToArray(); retainedCompeting = [0x51, 0x52];
            row.Status = UserSyncSnapshotStatus.IsolatedFork;
            row.ConflictingEnvelopePayload = retainedCompeting.ToArray();
            row.ConflictingSnapshotHash = new byte[32];
            snapshots.Update(row);
            await scope.ServiceProvider.GetRequiredService<IUserSyncFaultService>().RecordAsync(new UserSyncFaultDescriptor
            {
                UserId = userId, Scope = UserSyncFaultScope.SnapshotFork, Kind = UserSyncFaultKind.SameRevisionFork,
                Status = UserSyncHealthStatus.TerminalConflict, OriginDeviceId = row.OriginDeviceId,
                OriginInstanceId = row.OriginInstanceId, KeyEpoch = row.UserKeyEpoch, OriginRevision = row.OriginRevision,
                ObservedHash = row.SnapshotHash.ToArray(), ConflictingHash = row.ConflictingSnapshotHash.ToArray(), BlocksLogin = true
            });
            await scope.ServiceProvider.GetRequiredService<PasswordManagerLocal.Common.Backend.Abstractions.Persistence.IUnitOfWork>().FlushWritesAsync();
        }
        using (var scope = target.Services.CreateScope())
        {
            var inbox = scope.ServiceProvider.GetRequiredService<IUserControlOperationInboxService>();
            Assert.AreEqual(UserControlOperationReceiptState.Applied,
                (await inbox.StoreAndApplyAsync(operation, source.Identity.LocalDeviceId)).State);
        }
        byte[][] receipts;
        using (var scope = target.Services.CreateScope())
            receipts = (await scope.ServiceProvider.GetRequiredService<IRevocationReceiptRepository>().ListAsync(removalOperationId))
                .Select(row => row.Payload.ToArray()).ToArray();
        Assert.IsNotEmpty(receipts);
        using (var scope = target.Services.CreateScope())
        {
            var inbox = scope.ServiceProvider.GetRequiredService<IUserControlOperationInboxService>();
            Assert.AreEqual(UserControlOperationReceiptState.Applied,
                (await inbox.StoreAndApplyAsync(operation, source.Identity.LocalDeviceId)).State);
        }
        using (var scope = target.Services.CreateScope())
        {
            Assert.IsNull(await scope.ServiceProvider.GetRequiredService<IUserRepository>().GetByIdAsync(userId));
            Assert.IsNotNull(await scope.ServiceProvider.GetRequiredService<IUserRepository>().GetByIdAsync(otherId));
            Assert.IsFalse(await scope.ServiceProvider.GetRequiredService<IDeletedUserBarrierRepository>().ExistsAsync(userId));
            Assert.IsFalse((await scope.ServiceProvider.GetRequiredService<IUserSyncFaultRepository>()
                .ListRecoverableLocalCanonicalAsync(DateTimeOffset.UtcNow.AddDays(1))).Any(row => row.UserId == userId),
                "Retained evidence without a mutable profile must not schedule recovery.");
            var fork = (await scope.ServiceProvider.GetRequiredService<IUserSyncSnapshotRepository>().ListForUserAsync(userId))
                .Single(row => row.Status == UserSyncSnapshotStatus.IsolatedFork);
            CollectionAssert.AreEqual(retainedOriginal, fork.EnvelopePayload);
            CollectionAssert.AreEqual(retainedCompeting, fork.ConflictingEnvelopePayload!);
            Assert.IsTrue((await scope.ServiceProvider.GetRequiredService<IUserSyncFaultRepository>().ListForUserAsync(userId))
                .Any(row => row.Kind == UserSyncFaultKind.SameRevisionFork && row.Status == UserSyncHealthStatus.TerminalConflict));
            Assert.IsNotNull(await scope.ServiceProvider.GetRequiredService<IUserControlOperationRepository>().GetByIdAsync(removalOperationId));
            Assert.IsFalse((await scope.ServiceProvider.GetRequiredService<IUserMembershipAuthorizationRepository>()
                .ListForUserAsync(userId)).Single(row => row.DeviceId == target.Identity.LocalDeviceId).IsActive);
            var after = await scope.ServiceProvider.GetRequiredService<IRevocationReceiptRepository>().ListAsync(removalOperationId);
            Assert.AreEqual(receipts.Length, after.Count);
            foreach (var bytes in receipts) Assert.IsTrue(after.Any(row => row.Payload.SequenceEqual(bytes)));
            Assert.IsFalse((await scope.ServiceProvider.GetRequiredService<IUserControlOperationRepository>().ListForUserAsync(userId))
                .Any(row => row.OperationType == UserControlOperationType.AccountDeletion));
        }
        Assert.AreEqual(originalDevice, target.Identity.LocalDeviceId);
        Assert.AreEqual(originalOrigin, target.Identity.OriginInstanceId);
        Assert.AreEqual(otherId, (await target.Endpoints.GetUserProfileInfoAsync(otherToken)).UId);
        var removedSession = await target.Endpoints.GetAuthSessionStatusAsync(targetToken);
        Assert.IsFalse(removedSession.IsAuthenticated);
        Assert.AreEqual(AuthSessionInvalidationReason.ProfileRemoved, removedSession.InvalidationReason);
        Assert.AreEqual(userId, (await source.Endpoints.GetUserProfileInfoAsync(token)).UId);
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => target.Endpoints.LoginAsync(target.CreateLoginRequest("disconnect_target")));
        var restart = await target.RestartAsync();
        try
        {
            using var scope = restart.Services.CreateScope();
            Assert.IsNull(await scope.ServiceProvider.GetRequiredService<IUserRepository>().GetByIdAsync(userId));
            Assert.IsNotNull(await scope.ServiceProvider.GetRequiredService<IUserRepository>().GetByIdAsync(otherId));
            Assert.AreEqual(originalOrigin, restart.Identity.OriginInstanceId);
            source.ConnectTo(restart); restart.ConnectTo(source);
            using var sourceScope = source.Services.CreateScope();
            var commits = sourceScope.ServiceProvider.GetRequiredService<IDeviceEnrollmentCommitRepository>();
            var originalCommit = (await commits.ListForUserAsync(userId))
                .Single(row => row.TargetDeviceId == originalDevice && row.TargetOriginInstanceId == originalOrigin);
            Assert.AreEqual(DeviceEnrollmentCommitStatus.Transferred, originalCommit.Status);
            var originalCommitVersion = originalCommit.Version;
            var retry = await restart.Endpoints.StartDeviceEnrollmentAsync();
            var denied = await Assert.ThrowsExactlyAsync<PasswordManagerLocal.Common.Contracts.Exceptions.Devices.DeviceEnrollmentException>(
                () => source.Endpoints.AddDeviceByCodeAsync(token, retry.Code));
            Assert.AreEqual(PasswordManagerLocal.Common.Contracts.Models.Enrollment.DeviceEnrollmentErrorCode.NewDeviceRejected, denied.ErrorCode);
            Assert.IsTrue(denied.IsKnownNotCommitted, "A revoked installation must be rejected without a new enrollment commit.");
            var afterDenied = (await commits.ListForUserAsync(userId))
                .Single(row => row.TargetDeviceId == originalDevice && row.TargetOriginInstanceId == originalOrigin);
            Assert.AreEqual(originalCommit.CommitId, afterDenied.CommitId);
            Assert.AreEqual(DeviceEnrollmentCommitStatus.Transferred, afterDenied.Status,
                "The failed retry must not re-open a previously completed enrollment commit.");
            Assert.AreEqual(originalCommitVersion, afterDenied.Version);
            Assert.IsNull(await sourceScope.ServiceProvider.GetRequiredService<IUserMembershipAuthorizationRepository>()
                .GetActiveAsync(userId, originalDevice, originalOrigin),
                "A previously removed installation must remain unauthorized after an explicit retry.");
            Assert.IsNull(await scope.ServiceProvider.GetRequiredService<IUserRepository>().GetByIdAsync(userId),
                "A removed identity must not inherit its previous account authority.");
        }
        finally { await restart.DisposeAsync(); }
    }

    [TestMethod]
    [TestCategory("EnrollmentSecurity")]
    [TestCategory("DeviceRemoval")]
    [Timeout(180_000)]
    public async Task ThreeDeviceReplacementRequiresSeparateFreshInteractiveEnrollment()
    {
        await using var source = await ProductionSyncTestHost.CreateAsync();
        await using var removed = await ProductionSyncTestHost.CreateAsync();
        await using var healthy = await ProductionSyncTestHost.CreateAsync();
        var token = await source.Endpoints.RegisterAsync(source.CreateRegistrationRequest("disconnect_target"));
        var userId = (await source.Endpoints.GetUserProfileInfoAsync(token)).UId;
        await source.Endpoints.AddNewPasswordAsync(token, new NewPasswordRequest
        {
            Name = "Preserved", Password = Encoding.UTF8.GetBytes("ExistingSecret123!")
        });
        foreach (var target in new[] { removed, healthy })
        {
            source.ConnectTo(target); target.ConnectTo(source);
            await source.EnableSyncAsync(token);
            var enrollment = await target.Endpoints.StartDeviceEnrollmentAsync();
            await source.Endpoints.AddDeviceByCodeAsync(token, enrollment.Code);
        }
        var healthyToken = await healthy.Endpoints.LoginAsync(healthy.CreateLoginRequest("disconnect_target"));
        var oldOrigin = removed.Identity.OriginInstanceId;
        var oldDevice = removed.Identity.LocalDeviceId;

        // The removed replica was enrolled before the healthy replica and needs that
        // membership transition before it can apply the signed removal.
        var healthyAdditionId = await GetAdditionOperationIdAsync(source, healthy, userId);
        await DeliverControlAsync(source, removed, healthyAdditionId);

        var removal = await source.Endpoints.DisconnectUserDeviceAsync(token, oldDevice, Password());
        Assert.IsTrue(removal.OperationId.HasValue, "Device removal must create a signed control operation.");
        await DeliverControlAsync(source, removed, removal.OperationId.Value);
        await DeliverControlAsync(source, healthy, removal.OperationId.Value);
        Assert.AreEqual(oldOrigin, removed.Identity.OriginInstanceId);
        using (var scope = removed.Services.CreateScope())
        {
            Assert.IsNull(await scope.ServiceProvider.GetRequiredService<IUserRepository>().GetByIdAsync(userId));
            Assert.IsNull(await scope.ServiceProvider.GetRequiredService<IUserMembershipAuthorizationRepository>()
                .GetActiveAsync(userId, oldDevice, oldOrigin));
        }

        // A fresh installation is a separate user action. Structural reset of the
        // original storage is covered by DatabaseResetAuthorizationTests.
        await using var fresh = await ProductionSyncTestHost.CreateAsync();
        source.ConnectTo(fresh); fresh.ConnectTo(source);
        using (var scope = fresh.Services.CreateScope())
        {
            Assert.AreEqual(0, (await scope.ServiceProvider.GetRequiredService<IUserRepository>().ListUserIdsAsync()).Count);
            Assert.AreEqual(0, (await scope.ServiceProvider.GetRequiredService<IUserMembershipAuthorizationRepository>()
                .ListForUserAsync(userId)).Count);
        }
        Assert.AreNotEqual(oldOrigin, fresh.Identity.OriginInstanceId);
        Assert.AreEqual(DeviceEnrollmentState.None, (await fresh.Endpoints.GetDeviceEnrollmentStatusAsync()).State);
        // A previous interactive code cannot serve as recovery authorization.
        var expiredApproval = await fresh.Endpoints.StartDeviceEnrollmentAsync();
        await fresh.Endpoints.CancelDeviceEnrollmentAsync();
        await Assert.ThrowsAsync<DeviceEnrollmentException>(() => source.Endpoints.AddDeviceByCodeAsync(token, expiredApproval.Code));
        using (var scope = source.Services.CreateScope())
            Assert.IsNull(await scope.ServiceProvider.GetRequiredService<IUserMembershipAuthorizationRepository>()
                .GetActiveAsync(userId, fresh.Identity.LocalDeviceId, fresh.Identity.OriginInstanceId));

        // Only this separate normal Add Device action approves fresh membership.
        var approved = await fresh.Endpoints.StartDeviceEnrollmentAsync();
        await source.Endpoints.AddDeviceByCodeAsync(token, approved.Code);
        var freshAdditionId = await GetAdditionOperationIdAsync(source, fresh, userId);
        await DeliverControlAsync(source, healthy, freshAdditionId);
        using (var scope = source.Services.CreateScope())
        {
            var membership = scope.ServiceProvider.GetRequiredService<IUserMembershipAuthorizationRepository>();
            Assert.IsNull(await membership.GetActiveAsync(userId, oldDevice, oldOrigin));
            Assert.IsNotNull(await membership.GetActiveAsync(userId, fresh.Identity.LocalDeviceId, fresh.Identity.OriginInstanceId));
            Assert.IsNotNull(await membership.GetActiveAsync(userId, healthy.Identity.LocalDeviceId, healthy.Identity.OriginInstanceId));
            Assert.IsFalse((await scope.ServiceProvider.GetRequiredService<IUserControlOperationRepository>().ListForUserAsync(userId))
                .Any(row => row.OperationType == UserControlOperationType.AccountDeletion));
        }
        using (var scope = healthy.Services.CreateScope())
        {
            var membership = scope.ServiceProvider.GetRequiredService<IUserMembershipAuthorizationRepository>();
            Assert.IsNull(await membership.GetActiveAsync(userId, oldDevice, oldOrigin));
            Assert.IsNotNull(await membership.GetActiveAsync(userId, fresh.Identity.LocalDeviceId, fresh.Identity.OriginInstanceId));
        }
        Assert.AreEqual("Preserved", (await source.Endpoints.GetSavedPasswordsAsync(token)).Passwords.Single().Name);
        Assert.AreEqual("Preserved", (await healthy.Endpoints.GetSavedPasswordsAsync(healthyToken)).Passwords.Single().Name);
    }

    private static async Task<Guid> GetAdditionOperationIdAsync(
        ProductionSyncTestHost source, ProductionSyncTestHost enrolled, Guid userId)
    {
        using var scope = source.Services.CreateScope();
        var authorization = await scope.ServiceProvider.GetRequiredService<IUserMembershipAuthorizationRepository>()
            .GetActiveAsync(userId, enrolled.Identity.LocalDeviceId, enrolled.Identity.OriginInstanceId);
        Assert.IsNotNull(authorization);
        Assert.IsTrue(authorization.AdditionOperationId.HasValue, "Enrollment must create a signed device addition.");
        return authorization.AdditionOperationId.Value;
    }

    private static async Task DeliverControlAsync(
        ProductionSyncTestHost source, ProductionSyncTestHost target, Guid operationId)
    {
        using var from = source.Services.CreateScope();
        var operation = await from.ServiceProvider.GetRequiredService<IUserControlOperationRepository>().GetByIdAsync(operationId);
        Assert.IsNotNull(operation);
        Assert.AreEqual(UserControlOperationStatus.Applied, operation.Status);

        using var to = target.Services.CreateScope();
        var receipt = await to.ServiceProvider.GetRequiredService<IUserControlOperationInboxService>().StoreAndApplyAsync(
            UserControlOperationEnvelopeUtil.Deserialize(operation.EnvelopePayload), source.Identity.LocalDeviceId);
        Assert.AreEqual(UserControlOperationReceiptState.Applied, receipt.State,
            $"{operation.OperationType} {operationId} to {target.Identity.LocalDeviceId}: {receipt.Detail}");
    }

    private static byte[] Password() => Encoding.UTF8.GetBytes("P@ssw0rd12345678");
}
