using Microsoft.Data.Sqlite;
using PasswordManagerLocal.Common.Backend.Configuration;
using PasswordManagerLocal.Common.Contracts.Exceptions.Database;

namespace PasswordManagerLocal.Common.Backend.Persistence;

internal sealed class BackendStorageCleaner
{
    private readonly BackendStoragePaths _paths;

    public BackendStorageCleaner(BackendStoragePaths paths)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
    }




    public void ClearSqlitePools() => SqliteConnection.ClearAllPools();


    public async Task DeleteDatabaseFilesAsync(CancellationToken cancellationToken)
    {
        using var fileLock = await StorageFileLock.AcquireAsync($"{_paths.DatabaseConfigPath}.lock", cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        // Fixed, empty, non-secret marker: a later process must not open partially
        // deleted storage or generate replacement keys after an interrupted reset.
        using (var marker = new FileStream(_paths.DatabaseResetPendingPath, FileMode.OpenOrCreate,
                   FileAccess.Write, FileShare.None, bufferSize: 1, FileOptions.WriteThrough))
            marker.Flush(flushToDisk: true);

        // Irreversible boundary. No caller cancellation or automatic cleanup retry
        // may detach the owner from the outcome after this point.
        try
        {
            DeleteDatabaseFilesCore();
            File.Delete(_paths.DatabaseResetPendingPath);
        }
        catch (Exception exception)
        {
            throw new DatabaseResetIncompleteException(exception);
        }
    }


    private void DeleteDatabaseFilesCore()
    {
        foreach (var path in _paths.EnumerateDatabaseImageFiles())
            DeleteFileIfExists(path);
        DeleteFileIfExists(_paths.SchemaMigrationIntentPath);
        DeleteFileIfExists($"{_paths.SchemaMigrationIntentPath}.tmp");
        DeleteFileIfExists(_paths.SchemaMigrationConfigStagePath);
        DeleteFileIfExists(_paths.SchemaMigrationConfigBackupPath);
        DeleteFileIfExists($"{_paths.SchemaMigrationConfigBackupPath}.tmp");
        DeleteFileIfExists(_paths.DatabaseConfigPath);
        DeleteFileIfExists($"{_paths.DatabaseConfigPath}.tmp");

        foreach (var temporaryConfigPath in Directory.EnumerateFiles(
                     _paths.RootDirectory,
                     _paths.GetTemporaryDatabaseConfigSearchPattern()))
        {
            DeleteFileIfExists(temporaryConfigPath);
        }
    }


    private static void DeleteFileIfExists(string path)
    {
        File.Delete(path);
    }
}
