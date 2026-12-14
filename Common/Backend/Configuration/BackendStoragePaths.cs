using PasswordManagerLocal.Common.Backend.Constants;

namespace PasswordManagerLocal.Common.Backend.Configuration;

public sealed class BackendStoragePaths
{
    public BackendStoragePaths(string rootDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);

        if (!Path.IsPathFullyQualified(rootDirectory))
            throw new ArgumentException("The backend storage root must be an absolute path.", nameof(rootDirectory));

        RootDirectory = Directory.CreateDirectory(rootDirectory).FullName;
        DatabasePath = Path.Combine(RootDirectory, ApplicationFileNames.DbFileName);
        DatabaseWalPath = $"{DatabasePath}-wal";
        DatabaseShmPath = $"{DatabasePath}-shm";
        DatabaseJournalPath = $"{DatabasePath}-journal";
        DatabaseConfigPath = Path.Combine(RootDirectory, ApplicationFileNames.DbConfigFileName);
        DatabaseResetPendingPath = $"{DatabaseConfigPath}.reset-pending";
        LogsDirectory = Path.Combine(RootDirectory, ApplicationFileNames.LogsFolderName);
    }

    public string RootDirectory { get; }
    public string DatabasePath { get; }
    public string DatabaseWalPath { get; }
    public string DatabaseShmPath { get; }
    public string DatabaseJournalPath { get; }
    public string DatabaseConfigPath { get; }
    public string DatabaseResetPendingPath { get; }
    internal string SchemaMigrationStagePath => $"{DatabasePath}.schema-stage";
    internal string SchemaMigrationBackupPath => $"{DatabasePath}.schema-backup";
    internal string SchemaMigrationIntentPath => $"{DatabasePath}.schema-intent";
    internal string SchemaMigrationConfigBackupPath => $"{DatabaseConfigPath}.schema-backup";
    internal string SchemaMigrationConfigStagePath => $"{DatabaseConfigPath}.schema-stage";
    public string LogsDirectory { get; }

    internal IEnumerable<string> EnumerateDatabaseImageFiles()
    {
        yield return DatabasePath;
        yield return DatabaseWalPath;
        yield return DatabaseShmPath;
        yield return DatabaseJournalPath;
        foreach (var path in EnumerateDatabaseCopyFiles())
            yield return path;
    }


    internal IEnumerable<string> EnumerateDatabaseCopyFiles()
    {
        // Recognize files left by older versions so startup preserves them and an explicit
        // reset can erase them along with the active vault.
        foreach (var path in new[]
                 {
                     SchemaMigrationStagePath, SchemaMigrationBackupPath,
                     $"{DatabasePath}.sqlite3mc-migration.tmp", $"{DatabasePath}.sqlcipher-migration.bak"
                 })
        {
            yield return path;
            yield return $"{path}-wal";
            yield return $"{path}-shm";
            yield return $"{path}-journal";
        }
    }


    public string GetTemporaryDatabaseConfigSearchPattern() =>
        $"{ApplicationFileNames.DbConfigFileName}.*.tmp";
}
