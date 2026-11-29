using Microsoft.Extensions.DependencyInjection;
using Microsoft.Data.Sqlite;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Diagnostics;
using PasswordManagerLocal.Common.Backend.Persistence;
using PasswordManagerLocal.Common.Backend.Configuration;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Abstractions.Security;
using PasswordManagerLocal.Common.Backend.Persistence.Migrations;

namespace PasswordManagerLocal.Common.Backend.Services;

internal sealed class BackendInitializationService : IBackendInitializationService
{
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

        if (await DatabaseEncryptionMigrator.MigrateIfRequiredAsync(
                _storagePaths,
                _connections.GetDatabasePassword(),
                cancellationToken))
        {
            BackendDebugLog.Info(
                "The existing SQLCipher database was migrated to the SQLite3MC ChaCha20 cipher.",
                "Initialization");
        }

        await using (var connection = _connections.CreateConnection())
        {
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
}
