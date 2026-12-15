using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Sync.Snapshots;

namespace PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Snapshots;

public sealed class FakeUserSnapshotInboxService : IUserSnapshotInboxService
{
    public UserSnapshotReceiptResult? Result { get; set; }

    public Task<UserSnapshotReceiptResult> StoreAsync(
        UserSnapshotEnvelope envelope,
        Guid transportPeerDeviceId,
        CancellationToken ct = default) =>
        Task.FromResult(Result ?? new UserSnapshotReceiptResult(
            envelope.UserId,
            envelope.OriginDeviceId,
            envelope.OriginInstanceId,
            envelope.OriginRevision,
            envelope.SnapshotHash.ToArray(),
            UserSnapshotReceiptState.StoredPending));
}
