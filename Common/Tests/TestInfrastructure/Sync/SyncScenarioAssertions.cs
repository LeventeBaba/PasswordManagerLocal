using Google.Protobuf;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Constants;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Sync.Tcp;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Devices;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Sync.ControlOperations;
using PasswordManagerLocal.Common.Core.Exceptions;
using PasswordManagerLocal.Common.Core.Requests.Passwords;

namespace PasswordManagerLocal.Common.Tests.TestInfrastructure.Sync;

internal static class SyncScenarioAssertions
{
    internal static HelloRequest CreateHelloRequest(IDeviceIdentityService identity) => new()
    {
        DatabaseVersion = DatabaseConstants.CurrentDbVersion,
        ProtocolVersion = SyncConstants.SyncProtocolVersion,
        DeviceId = identity.DeviceIdHex,
        SignPub = ByteString.CopyFrom(identity.SignPublicKey)
    };


    internal static async Task<PeerConnectionContext> AcceptHelloAsync(
        ProductionSyncTestHost sender, ProductionSyncTestHost receiver, CancellationToken ct = default)
    {
        var request = CreateHelloRequest(sender.Identity);
        var context = new PeerConnectionContext
        {
            ClientCertificateFingerprint = sender.Identity.FingerprintHex,
            RemoteIpAddress = "127.0.0.1"
        };
        var reply = await receiver.ProtocolHandler.HelloAsync(request, context, ct);
        Assert.IsTrue(reply.Ok, "The enrolled device must authenticate before exercising the incoming protocol.");
        context.SyncHelloAccepted = true;
        context.RemoteDatabaseVersion = request.DatabaseVersion;
        context.RemoteProtocolVersion = request.ProtocolVersion;
        return context;
    }


    internal static async Task<Ack> DeliverDeltaAsync(EnrolledSyncPair pair, NetworkDelta delta, CancellationToken ct = default)
    {
        var context = await AcceptHelloAsync(pair.Source, pair.Target, ct);
        return await pair.Target.ProtocolHandler.PushDeltaAsync(SingleDeltaAsync(delta), context, ct);
    }


    internal static async IAsyncEnumerable<DeltaChunk> SingleDeltaAsync(NetworkDelta delta)
    {
        yield return DeltaMapping.ToProto(delta);
        await Task.Yield();
    }


    internal static UserSnapshotRequest CreateSnapshotRequest(UserSyncSnapshot snapshot) => new()
    {
        UserId = snapshot.UserId.ToString("N"),
        OriginDeviceId = snapshot.OriginDeviceId.ToString("N"),
        OriginInstanceId = snapshot.OriginInstanceId.ToString("N"),
        UserKeyEpoch = snapshot.UserKeyEpoch,
        MembershipEpoch = snapshot.MembershipEpoch,
        OriginRevision = snapshot.OriginRevision,
        ExpectedSnapshotHash = ByteString.CopyFrom(snapshot.SnapshotHash)
    };


    internal static async Task PauseAutomaticDeliveryAsync(EnrolledSyncPair pair, CancellationToken ct = default)
    {
        pair.Source.EndpointsCache.Clear();
        pair.Target.EndpointsCache.Clear();
        await pair.Source.WaitForSyncIdleAsync(pair.Target.Identity.LocalDeviceId, ct);
        await pair.Target.WaitForSyncIdleAsync(pair.Source.Identity.LocalDeviceId, ct);
        pair.Source.EndpointsCache.Clear();
        pair.Target.EndpointsCache.Clear();
        // Release initial login projection gates before testing synchronous merge admission.
        await pair.Source.Endpoints.GetSavedPasswordsAsync(pair.SourceToken, ct);
        await pair.Target.Endpoints.GetSavedPasswordsAsync(pair.TargetToken, ct);
    }


    internal static async Task<NetworkDelta> BuildLatestUserDeltaAsync(
        ProductionSyncTestHost source, ProductionSyncTestHost target, Guid? forUser = null, CancellationToken ct = default)
    {
        using var scope = source.Services.CreateScope();
        var services = scope.ServiceProvider;
        var userId = forUser ?? (await services.GetRequiredService<IUserRepository>().ListUserIdsAsync(ct)).Single();
        var peer = await services.GetRequiredService<IDeviceRepository>().GetByIdWithUserDevicesAsync(target.Identity.LocalDeviceId, ct)
            ?? throw new InvalidOperationException("The enrolled target is missing.");
        return await services.GetRequiredService<IOutgoingDeltaBuilderService>().BuildAsync(
            new SyncItem { ModelId = userId, ModelType = SyncModelType.User, ChangeType = SyncChangeType.Updated }, peer, ct);
    }


    internal static Guid GetLifecycleUserId(ThreeDeviceSyncMesh setup) =>
        setup.Original.Services.GetRequiredService<ITokenService>().GetUidOrThrow(setup.OriginalToken);


    internal static async Task AssertSessionInvalidatedAsync(
        ProductionSyncTestHost host, Guid token, AuthSessionInvalidationReason reason)
    {
        var status = await host.Endpoints.GetAuthSessionStatusAsync(token);
        Assert.IsFalse(status.IsAuthenticated);
        Assert.AreEqual(reason, status.InvalidationReason);
        await Assert.ThrowsExactlyAsync<InvalidTokenException>(() => host.Endpoints.GetSavedPasswordsAsync(token));
    }


    internal static async Task<bool> HasAppliedLifecycleOperationAsync(
        ProductionSyncTestHost host, Guid operationId, UserControlOperationType type)
    {
        using var scope = host.Services.CreateScope();
        var operation = await scope.ServiceProvider.GetRequiredService<IUserControlOperationRepository>()
            .GetByIdAsync(operationId);
        return operation is { Status: UserControlOperationStatus.Applied } && operation.OperationType == type;
    }


    internal static async Task<bool> HasRevocationReceiptFromAsync(ProductionSyncTestHost holder, Guid operationId,
        ProductionSyncTestHost recipient)
    {
        using var scope = holder.Services.CreateScope();
        var rows = await scope.ServiceProvider.GetRequiredService<IRevocationReceiptRepository>().ListAsync(operationId);
        return rows.Any(row => row.RecipientDeviceId == recipient.Identity.LocalDeviceId &&
            row.RecipientOriginInstanceId == recipient.Identity.OriginInstanceId && row.Kind == RevocationReceiptKind.Applied &&
            RevocationDeliveryReceiptUtil.Deserialize(row.Payload).OperationId == operationId);
    }


    internal static async Task<bool> HasActiveMembershipForDeviceAsync(
        ProductionSyncTestHost host,
        Guid deviceId)
    {
        using var scope = host.Services.CreateScope();
        var deviceRepository = scope.ServiceProvider.GetRequiredService<IDeviceRepository>();
        var userIds = await deviceRepository.ListActiveUserIdsAsync(deviceId);
        return userIds.Count == 1;
    }


    internal static async Task<bool> HasPasswordAsync(
        ProductionSyncTestHost host,
        Guid token,
        string name) =>
        (await host.Endpoints.GetSavedPasswordsAsync(token))
        .Passwords.Any(password => password.Name == name);


    internal static async Task AddPasswordAsync(
        ProductionSyncTestHost host,
        Guid token,
        string name,
        byte[] secret,
        CancellationToken ct = default)
    {
        await host.Endpoints.AddNewPasswordAsync(token, new NewPasswordRequest
        {
            Name = name,
            Description = $"Created by {name} in the three-device end-to-end scenario.",
            Color = "#FF123456",
            Password = secret,
            TagIds = []
        }, ct);
    }


    internal static async Task AssertPasswordSecretAsync(
        ProductionSyncTestHost host,
        Guid token,
        string name,
        byte[] expectedSecret)
    {
        var data = await host.Endpoints.GetSavedPasswordsAsync(token);
        var password = data.Passwords.Single(item => item.Name == name);
        CollectionAssert.AreEqual(
            expectedSecret,
            await host.Endpoints.GetUnsecurePasswordAsync(token, password.Id));
    }


    internal static void AssertDeviceIds(
        IEnumerable<Guid> actualDeviceIds,
        params Guid[] expectedDeviceIds)
    {
        CollectionAssert.AreEquivalent(expectedDeviceIds, actualDeviceIds.ToArray());
    }


    internal static async Task AssertOnlineDevicesAsync(
        ProductionSyncTestHost observer,
        Guid observerToken,
        params Guid[] remoteDeviceIds)
    {
        var devices = await observer.Endpoints.GetUserDevicesAsync(observerToken);
        foreach (var remoteDeviceId in remoteDeviceIds)
        {
            Assert.IsTrue(
                devices.Any(device => device.DeviceId == remoteDeviceId && device.IsOnline),
                $"Device {observer.Identity.LocalDeviceId} did not report peer {remoteDeviceId} as online.");
        }
    }
}
