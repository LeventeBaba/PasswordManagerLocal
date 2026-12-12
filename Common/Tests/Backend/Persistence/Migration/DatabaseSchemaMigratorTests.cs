using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Configuration;
using PasswordManagerLocal.Common.Backend.Constants;
using PasswordManagerLocal.Common.Backend.Persistence;
using PasswordManagerLocal.Common.Backend.Persistence.Migrations;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Backend.Persistence.Migration;

[TestClass]
[TestCategory("MigrationStorage")]
public sealed class DatabaseSchemaMigratorTests
{
    private static readonly DatabaseMigrationStoragePolicy AvailableSpace = new(availableSpace: _ => long.MaxValue);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ExistingFormat12_UpgradesWithSameKeyAndRetainsSnapshotEvidence(bool reorderColumns)
    {
        using var directory = new TemporaryDirectory();
        var paths = new BackendStoragePaths(directory.Path);
        var protector = new TestKeyProtector();
        var (password, sourceConfig) = await CreateLegacyVaultAsync(paths, protector, reorderColumns);
        var retiredCopy = $"{paths.DatabasePath}.sqlcipher-migration.bak";
        await File.WriteAllTextAsync(retiredCopy, "retained recovery file");

        await DatabaseSchemaMigrator.MigrateIfRequiredAsync(paths, protector, CancellationToken.None, AvailableSpace);
        await DatabaseSchemaMigrator.MigrateIfRequiredAsync(paths, protector, CancellationToken.None, AvailableSpace);

        var committedConfig = DbConfigManager.ReadConfiguration(paths.DatabaseConfigPath, out var version);
        Assert.AreEqual(13, version);
        CollectionAssert.AreEqual(sourceConfig[DatabaseConstants.DbConfigHeaderLength..],
            committedConfig[DatabaseConstants.DbConfigHeaderLength..]);
        Assert.AreEqual(password, DbConfigManager.GetOrCreateDatabasePassword(paths, protector));
        Assert.IsFalse(File.Exists(paths.SchemaMigrationIntentPath));
        Assert.IsTrue(File.Exists(paths.SchemaMigrationBackupPath));
        CollectionAssert.AreEqual(sourceConfig, File.ReadAllBytes(paths.SchemaMigrationConfigBackupPath));
        Assert.AreEqual("retained recovery file", await File.ReadAllTextAsync(retiredCopy));

        await using var connection = SqliteConnectionFactory.CreateSchemaMigrationConnection(paths.DatabasePath, password, AvailableSpace);
        await connection.OpenAsync();
        Assert.AreEqual(13L, await ScalarAsync(connection, "PRAGMA user_version;"));
        Assert.AreEqual("AABB", await ScalarAsync(connection, "SELECT hex(EncryptedUserPasswordsDataPayload) FROM Users;"));
        Assert.AreEqual("CCDD", await ScalarAsync(connection, "SELECT hex(EnvelopePayload) FROM UserSyncSnapshots;"));
        Assert.AreEqual(7L, await ScalarAsync(connection, "SELECT HighestStoredRevision FROM UserRevisionKnowledge;"));
        Assert.AreEqual("CAFE", await ScalarAsync(connection, "SELECT hex(ObservedHash) FROM UserSyncFaults;"));
        Assert.AreEqual(1L, await ScalarAsync(connection, "SELECT COUNT(*) FROM UserSyncSnapshots WHERE ConflictingEnvelopePayload IS NULL;"));
        Assert.AreEqual(0L, await ScalarAsync(connection, "SELECT COUNT(*) FROM pragma_foreign_key_list('UserSyncSnapshots');"));
        Assert.AreEqual(1L, await ScalarAsync(connection, "SELECT RowCount FROM StorageUsage WHERE TableName = 'UserSyncSnapshots';"));
    }

    [TestMethod]
    [DataRow("ALTER TABLE UserSyncSnapshots ADD COLUMN UnexpectedColumn TEXT;")]
    [DataRow("ALTER TABLE UserSyncSnapshots DROP COLUMN ConflictingSnapshotHash;")]
    [DataRow("ALTER TABLE UserSyncSnapshots RENAME COLUMN ConflictingSnapshotHash TO UnexpectedColumn;")]
    public async Task UnexpectedFormat12Columns_AreRejectedBeforeStaging(string schemaChange)
    {
        using var directory = new TemporaryDirectory();
        var paths = new BackendStoragePaths(directory.Path);
        var protector = new TestKeyProtector();
        var (password, sourceConfig) = await CreateLegacyVaultAsync(paths, protector);
        await using (var connection = SqliteConnectionFactory.CreateSchemaMigrationConnection(paths.DatabasePath, password, AvailableSpace))
        {
            await connection.OpenAsync();
            await AppDatabaseInitializer.ExecuteAsync(connection, null, schemaChange, CancellationToken.None);
        }

        var failure = await Assert.ThrowsExactlyAsync<IOException>(() =>
            DatabaseSchemaMigrator.MigrateIfRequiredAsync(paths, protector, CancellationToken.None, AvailableSpace));

        Assert.AreEqual("The format-12 table UserSyncSnapshots has unexpected columns.", failure.InnerException?.Message);
        CollectionAssert.AreEqual(sourceConfig, File.ReadAllBytes(paths.DatabaseConfigPath));
        Assert.IsFalse(File.Exists(paths.SchemaMigrationStagePath));
        Assert.IsFalse(File.Exists(paths.SchemaMigrationIntentPath));
    }

    [TestMethod]
    public async Task InsufficientWorkspace_LeavesFormat12AuthoritativeAndAllowsRetry()
    {
        using var directory = new TemporaryDirectory();
        var paths = new BackendStoragePaths(directory.Path);
        var protector = new TestKeyProtector();
        var (password, sourceConfig) = await CreateLegacyVaultAsync(paths, protector);

        await Assert.ThrowsExactlyAsync<IOException>(() =>
            DatabaseSchemaMigrator.MigrateIfRequiredAsync(paths, protector, CancellationToken.None,
                new DatabaseMigrationStoragePolicy(availableSpace: _ => 0)));
        CollectionAssert.AreEqual(sourceConfig, File.ReadAllBytes(paths.DatabaseConfigPath));
        Assert.IsFalse(File.Exists(paths.SchemaMigrationIntentPath));
        await using (var original = SqliteConnectionFactory.CreateSchemaMigrationConnection(paths.DatabasePath, password, AvailableSpace))
        {
            await original.OpenAsync();
            Assert.AreEqual(0L, await ScalarAsync(original, "PRAGMA user_version;"));
            Assert.AreEqual("AABB", await ScalarAsync(original, "SELECT hex(EncryptedUserPasswordsDataPayload) FROM Users;"));
        }

        await DatabaseSchemaMigrator.MigrateIfRequiredAsync(paths, protector, CancellationToken.None, AvailableSpace);
        _ = DbConfigManager.ReadConfiguration(paths.DatabaseConfigPath, out var version);
        Assert.AreEqual(13, version);
    }

    [TestMethod]
    public async Task RestartAfterConfigurationFence_CompletesTheRecordedPromotion()
    {
        using var directory = new TemporaryDirectory();
        var paths = new BackendStoragePaths(directory.Path);
        var protector = new TestKeyProtector();
        var (password, _) = await CreateLegacyVaultAsync(paths, protector);
        await DatabaseSchemaMigrator.MigrateIfRequiredAsync(paths, protector, CancellationToken.None, AvailableSpace);
        var original = File.ReadAllBytes(paths.SchemaMigrationBackupPath);
        var originalConfig = File.ReadAllBytes(paths.SchemaMigrationConfigBackupPath);
        var upgraded = File.ReadAllBytes(paths.DatabasePath);
        var fencedConfig = File.ReadAllBytes(paths.DatabaseConfigPath);
        File.WriteAllBytes(paths.SchemaMigrationStagePath, upgraded);
        File.WriteAllBytes(paths.DatabasePath, original);
        File.WriteAllText(paths.SchemaMigrationIntentPath, string.Join("\n", "PML-schema-intent-1", "12", "13",
            Digest(original), Digest(upgraded), Digest(originalConfig), Digest(fencedConfig)));

        Assert.ThrowsExactly<IOException>(() => DbConfigManager.GetOrCreateDatabasePassword(paths, protector));
        await DatabaseSchemaMigrator.MigrateIfRequiredAsync(paths, protector, CancellationToken.None, AvailableSpace);
        Assert.IsFalse(File.Exists(paths.SchemaMigrationIntentPath));
        Assert.AreEqual(password, DbConfigManager.GetOrCreateDatabasePassword(paths, protector));
        CollectionAssert.AreEqual(original, File.ReadAllBytes(paths.SchemaMigrationBackupPath));
        await using var connection = SqliteConnectionFactory.CreateSchemaMigrationConnection(paths.DatabasePath, password, AvailableSpace);
        await connection.OpenAsync();
        Assert.AreEqual(13L, await ScalarAsync(connection, "PRAGMA user_version;"));
        Assert.AreEqual("CCDD", await ScalarAsync(connection, "SELECT hex(EnvelopePayload) FROM UserSyncSnapshots;"));
    }

    private static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private static async Task<(string Password, byte[] Configuration)> CreateLegacyVaultAsync(
        BackendStoragePaths paths, TestKeyProtector protector, bool reorderColumns = false)
    {
        var password = DbConfigManager.GetOrCreateDatabasePassword(paths, protector);
        var options = new SqliteConnectionStringBuilder(
            SqliteConnectionFactory.CreateRuntimeConnectionString(paths.DatabasePath, password)) { Pooling = false };
        await using (var connection = new SqliteConnectionFactory(options.ToString()).CreateConnection())
        {
            await connection.OpenAsync();
            await AppDatabaseInitializer.ExecuteAsync(connection, null, "PRAGMA journal_mode = WAL; PRAGMA foreign_keys = ON;", CancellationToken.None);
            using var fixture = typeof(DatabaseSchemaMigratorTests).Assembly.GetManifestResourceStream(
                "PasswordManagerLocal.Common.Tests.Backend.Persistence.Migration.V12Schema.sql")!;
            using var reader = new StreamReader(fixture);
            var schema = await reader.ReadToEndAsync();
            await AppDatabaseInitializer.ExecuteAsync(connection, null,
                reorderColumns ? UseLegacyColumnOrder(schema) : schema, CancellationToken.None);
            await AppDatabaseInitializer.ExecuteAsync(connection, null, """
                INSERT INTO Users VALUES ('user', x'01', x'02', x'03', x'AABB', 1, 'device', 'origin', 5,
                    '2026-01-01', x'04', 1, '2026-01-01', 2, x'05', x'06', '2026-01-01',
                    '2026-01-01', '2026-01-01', x'07', x'08');
                INSERT INTO UserSyncSnapshots (Id, ConflictingSnapshotHash, CreatedAtUtc, EnvelopePayload,
                    LastReceivedFromDeviceId, MembershipEpoch, OriginDeviceId, OriginInstanceId, OriginRevision,
                    OriginSignPublicKey, OriginSignature, QuarantineReason, ReceivedAtUtc, SnapshotHash,
                    Status, UserId, UserKeyEpoch)
                VALUES ('snapshot', x'01', '2026-01-01', x'CCDD', NULL, 2,
                    'device', 'origin', 7, x'02', x'03', 'existing fork', '2026-01-01', x'04', 2, 'user', 1);
                INSERT INTO UserRevisionKnowledge (UserId, OriginDeviceId, OriginInstanceId, UserKeyEpoch,
                    HighestMergedRevision, HighestStoredRevision, HighestStoredSnapshotHash, LastUpdatedAtUtc)
                VALUES ('user', 'device', 'origin', 1, 5, 7, x'04', '2026-01-01');
                INSERT INTO UserSyncFaults (Id, AffectedComponent, BlocksGarbageCollection, BlocksLifecycle, BlocksLogin,
                    BlocksMerge, BlocksPublishing, ConflictingHash, DiagnosticCode, ExpectedHash, FirstDetectedAtUtc,
                    Kind, LastDetectedAtUtc, ObservedHash, RecoveryAttemptCount, Scope, Status, UserId)
                VALUES ('fault', 'snapshot', 1, 0, 0, 1, 0, x'01', 'fork', x'04', '2026-01-01',
                    15, '2026-01-01', x'CAFE', 0, 2, 7, 'user');
                """, CancellationToken.None);
        }
        var configuration = File.ReadAllBytes(paths.DatabaseConfigPath);
        DbConfigManager.SetConfigurationVersion(configuration, 12);
        File.WriteAllBytes(paths.DatabaseConfigPath, configuration);
        return (password, configuration);
    }

    private static string UseLegacyColumnOrder(string schema)
    {
        var lines = schema.Split('\n');

        Reorder("UserSyncSnapshots",
            [
                "Id", "UserId", "OriginDeviceId", "OriginInstanceId", "OriginRevision", "UserKeyEpoch",
                "MembershipEpoch", "CreatedAtUtc", "ReceivedAtUtc", "LastReceivedFromDeviceId", "SnapshotHash",
                "OriginSignPublicKey", "OriginSignature", "EnvelopePayload", "Status", "QuarantineReason",
                "ConflictingSnapshotHash"
            ]);
        Reorder("UserRevisionKnowledge");
        Reorder("UserSyncFaults");
        return string.Join('\n', lines);

        void Reorder(string table, string[]? order = null)
        {
            var start = Array.FindIndex(lines, line =>
                line.StartsWith($"CREATE TABLE \"{table}\" (", StringComparison.Ordinal)) + 1;
            var end = Array.FindIndex(lines, start, line =>
                line.TrimStart().StartsWith("CONSTRAINT ", StringComparison.Ordinal));
            if (start == 0 || end <= start)
                throw new InvalidDataException($"The test fixture is missing the column definitions for {table}.");

            var columns = lines[start..end];
            var reordered = order is null
                ? columns.AsEnumerable().Reverse()
                : order.Select(name => columns.Single(line =>
                    line.TrimStart().StartsWith($"\"{name}\" ", StringComparison.Ordinal)));
            reordered.ToArray().CopyTo(lines, start);
        }
    }

    private static async Task<object?> ScalarAsync(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteScalarAsync();
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        private readonly DirectoryInfo _directory =
            Directory.CreateTempSubdirectory("PasswordManagerLocal.SchemaMigrationTests-");

        public string Path => _directory.FullName;

        public void Dispose() => _directory.Delete(recursive: true);
    }
}
