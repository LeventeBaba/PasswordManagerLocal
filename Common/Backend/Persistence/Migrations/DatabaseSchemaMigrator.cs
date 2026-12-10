using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using PasswordManagerLocal.Common.Backend.Abstractions.Security;
using PasswordManagerLocal.Common.Backend.Configuration;
using PasswordManagerLocal.Common.Backend.Constants;
using PasswordManagerLocal.Common.Backend.Security;

namespace PasswordManagerLocal.Common.Backend.Persistence.Migrations;

/// <summary>Runs registered schema upgrades before ordinary repositories can open the vault.</summary>
internal static class DatabaseSchemaMigrator
{
    private static readonly IDatabaseSchemaMigration[] Migrations = [new V12ToV13Migration()];

    public static async Task MigrateIfRequiredAsync(
        BackendStoragePaths paths, IKeyProtector protector, CancellationToken ct,
        DatabaseMigrationStoragePolicy? storagePolicy = null)
    {
        // The platform runtime also owns the installation. On Windows the old Agent
        // participates in that process lock, even though it does not know this migration.
        using var fileLock = await StorageFileLock.AcquireAsync($"{paths.DatabaseConfigPath}.lock", ct);
        if (Path.Exists(paths.DatabaseResetPendingPath))
            throw new DatabaseResetIncompleteException();

        var hasIntent = Path.Exists(paths.SchemaMigrationIntentPath);
        if (!File.Exists(paths.DatabaseConfigPath) && !hasIntent)
            return; // Normal initialization handles missing configuration and fresh installs.

        var isSchemaUpgrade = hasIntent;
        byte[]? configuration = null;
        byte[]? targetConfiguration = null;
        try
        {
            configuration = DbConfigManager.ReadConfiguration(paths.DatabaseConfigPath, out var sourceVersion);
            if (!hasIntent && sourceVersion >= DatabaseConstants.OldestSupportedDbVersion)
                return; // Also leaves unsupported future configurations to the normal version check.

            var storage = storagePolicy ?? new DatabaseMigrationStoragePolicy();
            if (hasIntent)
            {
                var intent = ReadIntent(paths);
                var chain = GetChain(intent.SourceVersion);
                if (chain.Count == 0 || intent.TargetVersion != DatabaseConstants.CurrentDbVersion ||
                    (sourceVersion != intent.SourceVersion && sourceVersion != intent.TargetVersion))
                    throw new InvalidDataException("The recorded schema migration is incompatible with this installation.");

                targetConfiguration = configuration.ToArray();
                DbConfigManager.SetConfigurationVersion(targetConfiguration, intent.TargetVersion);
                if (Fingerprint(targetConfiguration) != intent.TargetConfiguration)
                    throw new InvalidDataException("The recorded migration belongs to a different configuration.");

                var password = DbConfigManager.UnprotectDatabasePassword(configuration, protector);
                await ResumePromotionAsync(paths, storage, intent, sourceVersion, targetConfiguration, password, ct);
                return;
            }

            var migrations = GetChain(sourceVersion);
            if (migrations.Count == 0)
                return;

            isSchemaUpgrade = true;
            var databasePassword = DbConfigManager.UnprotectDatabasePassword(configuration, protector);
            await PrepareSourceAsync(paths, storage, databasePassword, migrations[0], ct);

            ValidateRollbackSlot(paths, sourceVersion);

            var sourceSize = storage.RequireFileWithinLimit(paths.DatabasePath);
            storage.RequireWorkingSpace(paths.RootDirectory, sourceSize);
            var sourceHash = await FingerprintFileAsync(paths.DatabasePath, storage, ct);

            // With no promotion intent and the original schema verified, these fixed slots
            // can only contain uncommitted work. Never reclaim them when authority is ambiguous.
            DeleteStagingArtifacts(paths);
            File.Delete(paths.SchemaMigrationBackupPath);
            File.Delete(paths.SchemaMigrationConfigBackupPath);
            await BoundedDatabaseFileCopy.CopyAndFlushAsync(paths.DatabasePath, paths.SchemaMigrationStagePath,
                storage.MaximumDatabaseBytes, ct);
            await BoundedDatabaseFileCopy.CopyAndFlushAsync(paths.DatabasePath, paths.SchemaMigrationBackupPath,
                storage.MaximumDatabaseBytes, ct);
            if (await FingerprintFileAsync(paths.SchemaMigrationStagePath, storage, ct) != sourceHash ||
                await FingerprintFileAsync(paths.SchemaMigrationBackupPath, storage, ct) != sourceHash)
                throw new IOException("The source changed while its encrypted copies were being prepared.");

            await WriteAndMoveAsync($"{paths.SchemaMigrationConfigBackupPath}.tmp", paths.SchemaMigrationConfigBackupPath,
                configuration, overwrite: false, ct);
            await UpgradeStageAsync(paths.SchemaMigrationStagePath, storage, databasePassword, migrations, ct);
            var targetHash = await FingerprintFileAsync(paths.SchemaMigrationStagePath, storage, ct);

            targetConfiguration = configuration.ToArray();
            DbConfigManager.SetConfigurationVersion(targetConfiguration, DatabaseConstants.CurrentDbVersion);
            var promotion = new PromotionIntent(sourceVersion, DatabaseConstants.CurrentDbVersion, sourceHash, targetHash,
                Fingerprint(configuration), Fingerprint(targetConfiguration));
            if (await FingerprintFileAsync(paths.DatabasePath, storage, ct) != sourceHash)
                throw new IOException("The source changed during migration preparation.");
            RequireNoSidecars(paths.DatabasePath);

            // Before either authoritative file is replaced, record the two exact database
            // generations and both possible protected configuration files.
            await WriteAndMoveAsync($"{paths.SchemaMigrationIntentPath}.tmp", paths.SchemaMigrationIntentPath,
                Encoding.ASCII.GetBytes(promotion.Encode()), overwrite: false, ct);
            await ResumePromotionAsync(paths, storage, promotion, sourceVersion, targetConfiguration, databasePassword, ct);
        }
        catch (Exception exception) when (isSchemaUpgrade && exception is not
            (OperationCanceledException or KeyProtectorUnavailableException or OutOfMemoryException))
        {
            // A migration failure must use startup's non-destructive storage retry flow,
            // rather than the recovery flow that offers destructive database reset.
            throw new IOException("The database schema upgrade could not finish safely. Existing files were retained.", exception);
        }
        finally
        {
            if (configuration is not null)
                CryptographicOperations.ZeroMemory(configuration);
            if (targetConfiguration is not null)
                CryptographicOperations.ZeroMemory(targetConfiguration);
        }
    }

    private static IReadOnlyList<IDatabaseSchemaMigration> GetChain(int source)
    {
        var chain = new List<IDatabaseSchemaMigration>();
        while (source < DatabaseConstants.CurrentDbVersion)
        {
            var migration = Migrations.SingleOrDefault(step => step.SourceVersion == source);
            if (migration is null)
                return [];
            if (migration.TargetVersion <= source || migration.TargetVersion > DatabaseConstants.CurrentDbVersion)
                throw new InvalidOperationException("A database migration has an invalid target version.");
            chain.Add(migration);
            source = migration.TargetVersion;
        }
        return chain;
    }

    private static async Task PrepareSourceAsync(BackendStoragePaths paths, DatabaseMigrationStoragePolicy storage,
        string password, IDatabaseSchemaMigration first, CancellationToken ct)
    {
        SqliteConnection.ClearAllPools();
        await using (var source = SqliteConnectionFactory.CreateSchemaMigrationConnection(paths.DatabasePath, password, storage))
        {
            await source.OpenAsync(ct);
            var marker = await ReadSchemaVersionAsync(source, null, ct);
            if (marker != 0 && marker != first.SourceVersion)
                throw new InvalidDataException("The database and protected configuration have different schema versions.");
            await first.ValidateSourceAsync(source, null, ct);
            await AppDatabaseInitializer.RunQuickCheckAsync(source, null, ct);
            await CheckForeignKeysAsync(source, null, ct);
            await CheckpointWalAsync(source, ct);
        }
        RequireNoSidecars(paths.DatabasePath);
    }

    private static async Task UpgradeStageAsync(string path, DatabaseMigrationStoragePolicy storage, string password,
        IReadOnlyList<IDatabaseSchemaMigration> migrations, CancellationToken ct)
    {
        await using (var stage = SqliteConnectionFactory.CreateSchemaMigrationConnection(path, password, storage))
        {
            await stage.OpenAsync(ct);
            await AppDatabaseInitializer.ExecuteAsync(stage, null, "PRAGMA synchronous = FULL;", ct);
            await using (var transaction = stage.BeginTransaction(deferred: false))
            {
                foreach (var migration in migrations)
                {
                    await migration.ValidateSourceAsync(stage, transaction, ct);
                    await migration.ApplyAsync(stage, transaction, ct);
                    await AppDatabaseInitializer.ExecuteAsync(stage, transaction,
                        $"PRAGMA user_version = {migration.TargetVersion};", ct);
                }
                await AppDatabaseInitializer.EnsureRecoveryJournalAsync(stage, transaction, ct);
                await SqliteStoragePolicy.InstallAsync(stage, transaction, ct);
                await CheckForeignKeysAsync(stage, transaction, ct);
                await transaction.CommitAsync(ct);
            }
            await CheckpointWalAsync(stage, ct);
        }
        RequireNoSidecars(path);
        using (var stagedFile = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            stagedFile.Flush(flushToDisk: true);
        await VerifyTargetAsync(path, storage, password, DatabaseConstants.CurrentDbVersion, ct);
    }

    private static async Task ResumePromotionAsync(BackendStoragePaths paths, DatabaseMigrationStoragePolicy storage,
        PromotionIntent intent, int configurationVersion, byte[] targetConfiguration, string password, CancellationToken ct)
    {
        RequireNoSidecars(paths.DatabasePath);
        var currentHash = await FingerprintFileAsync(paths.DatabasePath, storage, ct);
        var configHash = FingerprintConfiguration(paths.DatabaseConfigPath);
        if (configHash != (configurationVersion == intent.SourceVersion ? intent.SourceConfiguration : intent.TargetConfiguration))
            throw new InvalidDataException("The protected configuration does not match the recorded migration.");

        RequireNoSidecars(paths.SchemaMigrationBackupPath);
        if (await FingerprintFileAsync(paths.SchemaMigrationBackupPath, storage, ct) != intent.SourceDatabase ||
            FingerprintConfiguration(paths.SchemaMigrationConfigBackupPath) != intent.SourceConfiguration)
            throw new InvalidDataException("The recorded encrypted rollback pair is missing or has changed.");

        if (currentHash == intent.SourceDatabase)
        {
            RequireNoSidecars(paths.SchemaMigrationStagePath);
            if (await FingerprintFileAsync(paths.SchemaMigrationStagePath, storage, ct) != intent.TargetDatabase)
                throw new InvalidDataException("The recorded encrypted migration copies are missing or have changed.");

            // Publish the downgrade fence first. If interrupted, v1.1 resumes with the
            // intent before opening the vault and v1.0 rejects the configuration version.
            if (configurationVersion == intent.SourceVersion)
            {
                await WriteAndMoveAsync(paths.SchemaMigrationConfigStagePath, paths.DatabaseConfigPath,
                    targetConfiguration, overwrite: true, ct);
            }
            ct.ThrowIfCancellationRequested();
            RequireNoSidecars(paths.DatabasePath);
            File.Move(paths.SchemaMigrationStagePath, paths.DatabasePath, overwrite: true);
        }
        else if (currentHash != intent.TargetDatabase)
        {
            throw new InvalidDataException("The database does not match the recorded migration.");
        }
        else if (configurationVersion == intent.SourceVersion)
        {
            // A filesystem can recover the two replacements in a different order.
            // Only the exact verified target image can authorize finishing this fence.
            await WriteAndMoveAsync(paths.SchemaMigrationConfigStagePath, paths.DatabaseConfigPath,
                targetConfiguration, overwrite: true, ct);
        }

        if (FingerprintConfiguration(paths.DatabaseConfigPath) != intent.TargetConfiguration ||
            await FingerprintFileAsync(paths.DatabasePath, storage, ct) != intent.TargetDatabase)
            throw new InvalidDataException("The promoted database or configuration changed unexpectedly.");

        await VerifyTargetAsync(paths.DatabasePath, storage, password, intent.TargetVersion, ct);
        RequireNoSidecars(paths.DatabasePath);

        // Keep one bounded encrypted rollback pair for support. Normal startup
        // never promotes this pair over newly saved or signed data.
        DeleteStagingArtifacts(paths);
        File.Delete(paths.SchemaMigrationIntentPath);
    }

    private static async Task VerifyTargetAsync(string path, DatabaseMigrationStoragePolicy storage,
        string password, int targetVersion, CancellationToken ct)
    {
        await using var connection = SqliteConnectionFactory.CreateSchemaMigrationConnection(path, password, storage);
        await connection.OpenAsync(ct);
        if (await ReadSchemaVersionAsync(connection, null, ct) != targetVersion)
            throw new InvalidDataException("The migrated vault does not contain its target schema marker.");
        await AppDatabaseInitializer.RunQuickCheckAsync(connection, null, ct);
        await CheckForeignKeysAsync(connection, null, ct);
        await using var transaction = connection.BeginTransaction(deferred: true);
        // Require actual target accounting before using its verification path.
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT COUNT(*) FROM StorageUsage;";
        if (Convert.ToInt64(await command.ExecuteScalarAsync(ct)) != SqliteStoragePolicy.Tables.Count)
            throw new InvalidDataException("The migrated vault has incomplete storage accounting.");
        await SqliteStoragePolicy.InstallAsync(connection, transaction, ct);
        await transaction.CommitAsync(ct);
    }

    private static async Task<int> ReadSchemaVersionAsync(SqliteConnection connection, SqliteTransaction? transaction, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct));
    }

    private static async Task CheckForeignKeysAsync(SqliteConnection connection, SqliteTransaction? transaction, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "PRAGMA foreign_key_check;";
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
            throw new InvalidDataException("An existing database relationship failed migration verification.");
    }

    private static void ValidateRollbackSlot(BackendStoragePaths paths, int sourceVersion)
    {
        RequireNoSidecars(paths.SchemaMigrationBackupPath);
        if (!File.Exists(paths.SchemaMigrationConfigBackupPath))
            return;

        var previous = DbConfigManager.ReadConfiguration(paths.SchemaMigrationConfigBackupPath, out var previousSource);
        CryptographicOperations.ZeroMemory(previous);
        if (previousSource != sourceVersion)
            throw new IOException("A previous upgrade's rollback files must be resolved before a later upgrade.");
    }

    private static async Task CheckpointWalAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
            throw new InvalidDataException("SQLite did not return a WAL checkpoint result.");

        if (reader.GetInt32(0) != 0)
        {
            throw new IOException(
                "The database could not be checkpointed because another SQLite connection is still using it.");
        }
    }

    private static bool HasSidecars(string path) =>
        Path.Exists($"{path}-wal") || Path.Exists($"{path}-shm") || Path.Exists($"{path}-journal");

    private static void RequireNoSidecars(string path)
    {
        if (HasSidecars(path))
            throw new IOException("The database still has journal or WAL files after closing its migration connection.");
    }

    private static void DeleteStagingArtifacts(BackendStoragePaths paths)
    {
        var stage = paths.SchemaMigrationStagePath;
        File.Delete($"{stage}-wal");
        File.Delete($"{stage}-shm");
        File.Delete($"{stage}-journal");
        File.Delete(stage);
        File.Delete(paths.SchemaMigrationConfigStagePath);
        File.Delete($"{paths.SchemaMigrationConfigBackupPath}.tmp");
        File.Delete($"{paths.SchemaMigrationIntentPath}.tmp");
    }

    private static async Task WriteAndMoveAsync(string temporaryPath, string destinationPath,
        byte[] content, bool overwrite, CancellationToken ct)
    {
        File.Delete(temporaryPath);
        await using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write,
                         FileShare.None, 4096, FileOptions.WriteThrough))
        {
            await stream.WriteAsync(content, ct);
            stream.Flush(flushToDisk: true);
        }
        ct.ThrowIfCancellationRequested();
        File.Move(temporaryPath, destinationPath, overwrite);
    }

    private static string FingerprintConfiguration(string path)
    {
        var bytes = DbConfigManager.ReadConfiguration(path, out _);
        try { return Fingerprint(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private static string Fingerprint(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private static async Task<string> FingerprintFileAsync(string path, DatabaseMigrationStoragePolicy storage, CancellationToken ct)
    {
        storage.RequireFileWithinLimit(path);
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
    }

    private static PromotionIntent ReadIntent(BackendStoragePaths paths)
    {
        using var stream = new FileStream(paths.SchemaMigrationIntentPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is <= 0 or > 512)
            throw new InvalidDataException("The schema migration intent has an invalid length.");
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        var parts = Encoding.ASCII.GetString(bytes).Split('\n');
        if (parts.Length != 7 || parts[0] != "PML-schema-intent-1" ||
            !int.TryParse(parts[1], out var source) || !int.TryParse(parts[2], out var target) ||
            parts.Skip(3).Any(part => part.Length != 64 || part.Any(c => c is not (>= '0' and <= '9' or >= 'A' and <= 'F'))))
            throw new InvalidDataException("The schema migration intent is invalid.");
        return new PromotionIntent(source, target, parts[3], parts[4], parts[5], parts[6]);
    }

    private sealed record PromotionIntent(int SourceVersion, int TargetVersion, string SourceDatabase, string TargetDatabase,
        string SourceConfiguration, string TargetConfiguration)
    {
        public string Encode() => FormattableString.Invariant(
            $"PML-schema-intent-1\n{SourceVersion}\n{TargetVersion}\n{SourceDatabase}\n{TargetDatabase}\n{SourceConfiguration}\n{TargetConfiguration}");
    }
}
