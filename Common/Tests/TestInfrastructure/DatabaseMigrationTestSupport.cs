using Microsoft.Data.Sqlite;

namespace PasswordManagerLocal.Common.Tests.Backend.Persistence;

internal static class DatabaseMigrationTestSupport
{
    internal const string TestPassword = "bWlncmF0aW9uLXRlc3QtZGF0YWJhc2Uta2V5";

    internal static string CreateLegacySqlCipherConnectionString(
        string databasePath,
        SqliteOpenMode mode = SqliteOpenMode.ReadWrite) =>
        new SqliteConnectionStringBuilder
        {
            DataSource = $"{new Uri(Path.GetFullPath(databasePath)).AbsoluteUri}?cipher=sqlcipher&legacy=4",
            Password = TestPassword,
            Mode = mode,
            Pooling = false
        }.ToString();

    internal sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "PasswordManagerLocal.DatabaseEncryptionMigrationTests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, recursive: true);
        }
    }
}
