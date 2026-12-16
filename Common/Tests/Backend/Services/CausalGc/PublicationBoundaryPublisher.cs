using Microsoft.Data.Sqlite;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Persistence;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using static PasswordManagerLocal.Common.Tests.TestInfrastructure.CausalCollectionTestSupport;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Backend.Services.CausalGc;

internal sealed class PublicationBoundaryPublisher(IUserSnapshotPublisherService inner, Func<Task> afterFlush) : IUserSnapshotPublisherService
{
    public async Task<UserSyncSnapshot> GetOrCreateAsync(User user, CancellationToken ct = default)
    {
        var snapshot = await inner.GetOrCreateAsync(user, ct); await afterFlush(); return snapshot;
    }


    public Task<UserSyncSnapshot?> GetLatestAsync(Guid userId, long userKeyEpoch, CancellationToken ct = default) => inner.GetLatestAsync(userId, userKeyEpoch, ct);


    public Task<UserSyncSnapshot> GetOrCreateAfterRecoveryAsync(User user, EncryptionKey key, UserSyncKeyConfidence confidence, CancellationToken ct = default) =>
        inner.GetOrCreateAfterRecoveryAsync(user, key, confidence, ct);
}
