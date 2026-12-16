using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Constants;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Repositories;
using PasswordManagerLocal.Common.Backend.Persistence;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

[TestClass]
public sealed class SyncTombstoneRepositoryTests
{
    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task UpsertAsync_WhenSafetyLimitReached_ThrowsWithoutDiscardingOlderTombstones()
    {
        await using var database = await SqliteRepositoryTestDatabase.CreateAsync();
        var startTs = DateTimeOffset.UtcNow.AddDays(-1).ToUnixTimeMilliseconds();

        const int capacity = TombstoneConstants.MaxSyncTombstones;
        await using (var connection = database.Connections.CreateConnection())
        {
            await connection.OpenAsync();
            using var transaction = connection.BeginTransaction();
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO "SyncTombstones" ("Id", "ModelId", "ModelType", "DeletedAtTs")
                VALUES ($id, $model, $type, $deleted);
                """;
            var id = insert.Parameters.Add("$id", SqliteType.Text);
            var model = insert.Parameters.Add("$model", SqliteType.Text);
            insert.Parameters.AddWithValue("$type", (byte)SyncModelType.Device);
            var deleted = insert.Parameters.Add("$deleted", SqliteType.Integer);
            insert.Prepare();

            for (var index = 0; index < capacity; index++)
            {
                id.Value = Guid.NewGuid().ToString();
                model.Value = Guid.NewGuid().ToString();
                deleted.Value = startTs + index;
                await insert.ExecuteNonQueryAsync();
            }

            await transaction.CommitAsync();
        }

        var rejectedModelId = Guid.NewGuid();
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            database.Tombstones.UpsertAsync(rejectedModelId, SyncModelType.Device, startTs + capacity));

        using var reader = database.OpenSession();
        var timestamps = await reader.ReadAsync("""
            SELECT "DeletedAtTs" FROM "SyncTombstones" ORDER BY "DeletedAtTs";
            """, row => row.GetInt64(0), default);

        CollectionAssert.AreEqual(Enumerable.Range(0, capacity).Select(index => startTs + index).ToArray(), timestamps);
        Assert.IsNull(await new SyncTombstoneRepository(reader).GetAsync(rejectedModelId, SyncModelType.Device));
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task UpsertAsync_SameTombstoneBeforeSave_CoalescesPendingWrite()
    {
        await using var database = await SqliteRepositoryTestDatabase.CreateAsync();
        var modelId = Guid.NewGuid();
        var olderTs = DateTimeOffset.UtcNow.AddMinutes(-2).ToUnixTimeMilliseconds();
        var newerTs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        await database.Tombstones.UpsertAsync(modelId, SyncModelType.User, olderTs);
        await database.Tombstones.UpsertAsync(modelId, SyncModelType.User, newerTs);
        Assert.AreEqual(1, await database.UnitOfWork.FlushWritesAsync());

        var tombstone = (await database.Tombstones.GetAsync(modelId, SyncModelType.User))!;
        Assert.AreEqual(modelId, tombstone.ModelId);
        Assert.AreEqual(SyncModelType.User, tombstone.ModelType);
        Assert.AreEqual(newerTs, tombstone.DeletedAtTs);
    }

}
