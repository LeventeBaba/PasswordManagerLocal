using PasswordManagerLocal.Common.Backend.Notifications;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Abstractions.Notifications;
using PasswordManagerLocal.Common.Backend.Configuration;
using PasswordManagerLocal.Common.Backend.Persistence;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Backend.Persistence;

internal sealed class SqliteSessionFixture(string directory, SqliteConnectionFactory connections, string databaseKey)
    : IDisposable
{
    public string DatabaseKey { get; } = databaseKey;

    public static async Task<SqliteSessionFixture> CreateAsync()
    {
        var directory = Path.Combine(Path.GetTempPath(), "PasswordManagerLocal.SessionTests", Guid.NewGuid().ToString("N"));
        try
        {
            var paths = new BackendStoragePaths(directory);
            using var encrypted = new SqliteConnectionFactory(paths, new TestKeyProtector()).CreateConnection();
            var options = new SqliteConnectionStringBuilder(encrypted.ConnectionString)
            {
                Pooling = false,
                DefaultTimeout = 1
            };
            var connections = new SqliteConnectionFactory(options.ToString());
            await using var connection = connections.CreateConnection();
            await AppDatabaseInitializer.InitializeAsync(connection);
            await connection.OpenAsync();
            using var command = connection.CreateCommand();
            command.CommandText = """CREATE TABLE "SessionRows" ("Id" TEXT PRIMARY KEY NOT NULL, "Value" BLOB NOT NULL);""";
            await command.ExecuteNonQueryAsync();
            return new SqliteSessionFixture(directory, connections, AppDatabaseTransactionRegistry.GetDatabaseKey(connection));
        }
        catch
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
            throw;
        }
    }


    public SqliteSession OpenSession(IBackendChangePublisher? publisher = null, IRevocationDeliveryActivity? activity = null) => new(connections, publisher, activity);


    public void Dispose() => Directory.Delete(directory, recursive: true);
}
