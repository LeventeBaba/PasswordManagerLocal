using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Internal.Recovery;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Sync.ControlOperations;
using PasswordManagerLocal.Common.Backend.Sync.Snapshots;

namespace PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Control;

public sealed class FakeUserMembershipAuthorizationService : IUserMembershipAuthorizationService
{
    public bool RejectLocalInstallation { get; set; }
    public Task<UserMembershipAuthorization> VerifyLocalInstallationAsync(Guid userId, long keyEpoch, long membershipEpoch, CancellationToken ct = default)
    {
        if (RejectLocalInstallation)
            throw new UnauthorizedAccessException("The local installation is not authorized.");
        return Task.FromResult(Create(userId, Guid.NewGuid(), Guid.NewGuid(), keyEpoch, membershipEpoch, []));
    }


    public Task<UserMembershipAuthorization> VerifyCapturedLocalInstallationAsync(Guid userId, long keyEpoch,
        long membershipEpoch, UserRecoveryAuthority authority, CancellationToken ct = default) =>
        VerifyLocalInstallationAsync(userId, keyEpoch, membershipEpoch, ct);


    public Task<UserMembershipAuthorization> VerifyCapturedSnapshotAuthorAsync(UserSnapshotEnvelope envelope,
        UserRecoveryAuthority authority, CancellationToken ct = default) => VerifySnapshotAuthorAsync(envelope, ct);

    public int ControlAuthorVerificationCalls { get; private set; }
    public Task<UserMembershipAuthorization> CreateGenesisAsync(User user, CancellationToken ct = default) =>
        Task.FromResult(Create(user.UId, Guid.NewGuid(), Guid.NewGuid(), user.KeyEpoch, user.MembershipEpoch, []));


    public Task<UserMembershipAuthorization> AuthorizeAdditionAsync(DeviceAdditionPayload payload, Guid operationId, byte[] operationHash, DateTimeOffset createdAtUtc, CancellationToken ct = default)
    {
        var authorization = Create(payload.UserId, payload.NewDeviceId, payload.NewOriginInstanceId, payload.KeyEpoch, payload.ResultingMembershipEpoch, payload.SignPublicKey);
        authorization.AuthorizationId = operationId;
        authorization.AdditionOperationId = operationId;
        authorization.AdditionOperationHash = operationHash.ToArray();
        authorization.CreatedAtUtc = createdAtUtc;
        return Task.FromResult(authorization);
    }


    public Task EndAuthorizationAsync(UserMembershipAuthorization authorization, DeviceRemovalPayload payload, Guid operationId, byte[] operationHash, DateTimeOffset createdAtUtc, CancellationToken ct = default)
    {
        authorization.IsActive = false;
        authorization.EndedMembershipEpoch = payload.ResultingMembershipEpoch;
        authorization.EndedAtUtc = createdAtUtc;
        return Task.CompletedTask;
    }


    public Task<UserMembershipAuthorization> VerifySnapshotAuthorAsync(UserSnapshotEnvelope envelope, CancellationToken ct = default)
    {
        UserSnapshotEnvelopeUtil.VerifyWithSigningKey(envelope, envelope.OriginSignPublicKey);
        return Task.FromResult(Create(envelope.UserId, envelope.OriginDeviceId, envelope.OriginInstanceId, envelope.UserKeyEpoch, envelope.MembershipEpoch, envelope.OriginSignPublicKey));
    }


    public Task<UserMembershipAuthorization> VerifyControlAuthorAsync(UserControlOperationEnvelope envelope, CancellationToken ct = default)
    {
        ControlAuthorVerificationCalls++;
        UserControlOperationEnvelopeUtil.VerifyWithSigningKey(envelope, envelope.OriginSignPublicKey);
        return Task.FromResult(Create(envelope.UserId, envelope.OriginDeviceId, envelope.OriginInstanceId, envelope.PreviousKeyEpoch, envelope.PreviousMembershipEpoch, envelope.OriginSignPublicKey));
    }


    private static UserMembershipAuthorization Create(Guid userId, Guid deviceId, Guid originId, long keyEpoch, long membershipEpoch, byte[] signKey) => new()
    {
        AuthorizationId = Guid.NewGuid(),
        UserId = userId,
        DeviceId = deviceId,
        OriginInstanceId = originId,
        MinimumKeyEpoch = Math.Max(1, keyEpoch),
        StartedMembershipEpoch = Math.Max(1, membershipEpoch),
        SignPublicKey = signKey.ToArray(),
        SignPublicKeyHash = signKey.Length == 0 ? [] : PasswordManagerLocal.Common.Backend.Security.Hashing.SHA256Hash(signKey),
        IsActive = true
    };
}
