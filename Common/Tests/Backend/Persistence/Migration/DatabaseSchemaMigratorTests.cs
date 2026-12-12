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
    public async Task ExistingFormat12_UpgradesWithSameKeyAndRetainsSnapshotEvidence()
    {
        using var directory = new TemporaryDirectory();
        var paths = new BackendStoragePaths(directory.Path);
        var protector = new TestKeyProtector();
        var (password, sourceConfig) = await CreateLegacyVaultAsync(paths, protector);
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
        Assert.AreEqual(1L, await ScalarAsync(connection, "SELECT COUNT(*) FROM UserSyncSnapshots WHERE ConflictingEnvelopePayload IS NULL;"));
        Assert.AreEqual(0L, await ScalarAsync(connection, "SELECT COUNT(*) FROM pragma_foreign_key_list('UserSyncSnapshots');"));
        Assert.AreEqual(1L, await ScalarAsync(connection, "SELECT RowCount FROM StorageUsage WHERE TableName = 'UserSyncSnapshots';"));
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
        BackendStoragePaths paths, TestKeyProtector protector)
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
            await AppDatabaseInitializer.ExecuteAsync(connection, null, await reader.ReadToEndAsync(), CancellationToken.None);
            await AppDatabaseInitializer.ExecuteAsync(connection, null, """
                INSERT INTO Users VALUES ('user', x'01', x'02', x'03', x'AABB', 1, 'device', 'origin', 5,
                    '2026-01-01', x'04', 1, '2026-01-01', 2, x'05', x'06', '2026-01-01',
                    '2026-01-01', '2026-01-01', x'07', x'08');
                INSERT INTO UserSyncSnapshots VALUES ('snapshot', x'01', '2026-01-01', x'CCDD', NULL, 2,
                    'device', 'origin', 7, x'02', x'03', 'existing fork', '2026-01-01', x'04', 2, 'user', 1);
                """, CancellationToken.None);
        }
        var configuration = File.ReadAllBytes(paths.DatabaseConfigPath);
        DbConfigManager.SetConfigurationVersion(configuration, 12);
        File.WriteAllBytes(paths.DatabaseConfigPath, configuration);
        return (password, configuration);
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
