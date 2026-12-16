using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Sync.Snapshots;

namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;

public interface IUserSnapshotInboxService
{
    Task<UserSnapshotReceiptResult> StoreAsync(UserSnapshotEnvelope envelope, Guid transportPeerDeviceId, CancellationToken ct = default);
}
