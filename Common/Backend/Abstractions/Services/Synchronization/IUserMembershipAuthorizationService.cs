using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Internal.Recovery;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Sync.ControlOperations;
using PasswordManagerLocal.Common.Backend.Sync.Snapshots;

namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;

public interface IUserMembershipAuthorizationService
{
    Task<UserMembershipAuthorization> VerifyLocalInstallationAsync(Guid userId, long keyEpoch, long membershipEpoch, CancellationToken ct = default);


    Task<UserMembershipAuthorization> CreateGenesisAsync(User user, CancellationToken ct = default);


    Task<UserMembershipAuthorization> AuthorizeAdditionAsync(DeviceAdditionPayload payload, Guid operationId, byte[] operationHash, DateTimeOffset createdAtUtc, CancellationToken ct = default);


    Task EndAuthorizationAsync(UserMembershipAuthorization authorization, DeviceRemovalPayload payload, Guid operationId, byte[] operationHash, DateTimeOffset createdAtUtc, CancellationToken ct = default);


    Task<UserMembershipAuthorization> VerifySnapshotAuthorAsync(UserSnapshotEnvelope envelope, CancellationToken ct = default);


    Task<UserMembershipAuthorization> VerifyControlAuthorAsync(UserControlOperationEnvelope envelope, CancellationToken ct = default);


    Task<UserMembershipAuthorization> VerifyCapturedLocalInstallationAsync(Guid userId, long keyEpoch,
        long membershipEpoch, UserRecoveryAuthority authority, CancellationToken ct = default);


    Task<UserMembershipAuthorization> VerifyCapturedSnapshotAuthorAsync(UserSnapshotEnvelope envelope,
        UserRecoveryAuthority authority, CancellationToken ct = default);
}

