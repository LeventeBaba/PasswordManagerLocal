using Microsoft.Extensions.DependencyInjection;
using Microsoft.Data.Sqlite;
using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Diagnostics;
using PasswordManagerLocal.Common.Backend.Persistence;
using PasswordManagerLocal.Common.Backend.Configuration;
using PasswordManagerLocal.Common.Backend.Constants;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Abstractions.Security;
using PasswordManagerLocal.Common.Backend.Persistence.Migrations;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Devices;
using PasswordManagerLocal.Common.Contracts.Exceptions;
using PasswordManagerLocal.Common.Contracts.Exceptions.Database;

namespace PasswordManagerLocal.Common.Backend.Services;

internal sealed class BackendInitializationService : IBackendInitializationService
{
    private const int MinimumSqlitePageSize = 512;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDeviceIdentityService _deviceIdentity;
    private readonly BackendStoragePaths _storagePaths;
    private readonly SqliteConnectionFactory _connections;
    private readonly IKeyProtector _keyProtector;
    private readonly ICriticalControlIngressStore? _criticalIngress;

    public BackendInitializationService(
        IServiceScopeFactory scopeFactory,
        IDeviceIdentityService deviceIdentity,
        BackendStoragePaths storagePaths,
        SqliteConnectionFactory connections,
        IKeyProtector keyProtector,
        ICriticalControlIngressStore? criticalIngress = null)
    {
        _scopeFactory = scopeFactory;
        _deviceIdentity = deviceIdentity;
        _storagePaths = storagePaths;
        _connections = connections;
        _keyProtector = keyProtector;
        _criticalIngress = criticalIngress;
    }




    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await InitializeCoreAsync(cancellationToken);
        }
        catch (SqliteException exception) when (exception.SqliteErrorCode is 11 or 26)
        {
            // CORRUPT and NOTADB do not reliably distinguish a mismatched encryption
            // key from damaged encrypted data. Busy, permission and I/O errors remain
            // ordinary startup/storage failures and do not authorize deletion.
            throw new DatabaseUnreadableException(exception);
        }
    }


    private async Task InitializeCoreAsync(CancellationToken cancellationToken)
    {
        BackendDebugLog.OperationStarted("Backend database and device identity initialization", "Initialization");

        await DatabaseSchemaMigrator.MigrateIfRequiredAsync(_storagePaths, _keyProtector, cancellationToken);

        await using (var connection = _connections.CreateConnection())
        {
            ValidateDatabaseImage();
            await AppDatabaseInitializer.InitializeAsync(connection, cancellationToken);
        }

        DbConfigManager.TryCleanupTemporaryConfigurationsForVerifiedDatabase(_storagePaths);

        await _deviceIdentity.InitializeAsync(cancellationToken);

        _criticalIngress?.Initialize();

        bool shouldEnableSync;
        using (var scope = _scopeFactory.CreateScope())
        {
            var localUserDevices = scope.ServiceProvider.GetRequiredService<ILocalUserDeviceRepository>();
            shouldEnableSync = await localUserDevices.AnySyncOnAsync(cancellationToken);
        }

        if (_deviceIdentity.IsSyncOn != shouldEnableSync)
            await _deviceIdentity.SetSyncOnAsync(shouldEnableSync, cancellationToken);

        BackendDebugLog.Info(
            $"Backend database and device identity initialization completed successfully. " +
            $"DeviceId={_deviceIdentity.LocalDeviceId:N}, DeviceType={_deviceIdentity.DeviceType}, SyncEnabled={_deviceIdentity.IsSyncOn}.",
            "Initialization");
    }


    private void ValidateDatabaseImage()
    {
        var database = new FileInfo(_storagePaths.DatabasePath);
        var exists = database.Exists;
        var length = exists ? database.Length : 0;
        if (length > StorageCapacityConstants.MainDatabaseBytes)
            throw new StorageCapacityExceededException();
        if (length >= MinimumSqlitePageSize)
            return;

        var hasSidecars = Path.Exists(_storagePaths.DatabaseWalPath) ||
                          Path.Exists(_storagePaths.DatabaseShmPath) ||
                          Path.Exists(_storagePaths.DatabaseJournalPath);

        if ((!exists && hasSidecars) || (length == 0 && _storagePaths.EnumerateDatabaseCopyFiles().Any(Path.Exists)))
            throw new DatabaseUnreadableException(new InvalidDataException(
                "The main vault image is missing or empty while recovery files remain. Existing files were preserved."));

        // An isolated partial page is too short to hold a SQLite database. Leave
        // images with journal recovery evidence for SQLite to handle.
        if (length > 0 && !hasSidecars)
            throw new DatabaseUnreadableException(new InvalidDataException(
                "The encrypted vault is shorter than a SQLite page. The file was preserved."));
    }
}
