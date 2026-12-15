using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Configuration;
using PasswordManagerLocal.Common.Backend.Persistence;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Services;
using PasswordManagerLocal.Common.Tests.Fakes.Devices;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using PasswordManagerLocal.Common.Core.Exceptions.Database;

namespace PasswordManagerLocal.Common.Tests.Backend.Hosting;

[TestClass]
[TestCategory("StoragePhysical")]
public sealed class DatabaseStartupStorageTests
{
    [TestMethod]
    [DataRow(-1, "-wal")]
    [DataRow(-1, ".schema-backup")]
    [DataRow(0, ".sqlite3mc-migration.tmp")]
    [DataRow(128, ".sqlcipher-migration.bak")]
    public async Task MissingOrDamagedVaultWithRecoveryFiles_StopsStartupAndPreservesStorage(
        int primaryImageLength, string recoverySuffix)
    {
        var directory = Directory.CreateTempSubdirectory("PasswordManagerLocal.DatabaseStartupTests-");
        try
        {
            var paths = new BackendStoragePaths(directory.FullName);
            var protector = new TestKeyProtector();
            _ = DbConfigManager.GetOrCreateDatabasePassword(paths, protector);

            var configuration = File.ReadAllBytes(paths.DatabaseConfigPath);
            var recoveryPath = paths.DatabasePath + recoverySuffix;
            const string evidence = "retained recovery file";
            File.WriteAllText(recoveryPath, evidence);
            var primaryImage = new byte[Math.Max(0, primaryImageLength)];
            if (primaryImageLength >= 0)
                File.WriteAllBytes(paths.DatabasePath, primaryImage);

            using var services = new ServiceCollection().BuildServiceProvider();
            var identity = new FakeDeviceIdentityService { IsInitialized = false };
            var factory = new SqliteConnectionFactory(paths, protector);
            var initialization = new BackendInitializationService(
                services.GetRequiredService<IServiceScopeFactory>(), identity, paths, factory, protector);

            await Assert.ThrowsExactlyAsync<DatabaseUnreadableException>(
                () => initialization.InitializeAsync());

            Assert.IsFalse(identity.IsInitialized);
            Assert.AreEqual(primaryImageLength >= 0, File.Exists(paths.DatabasePath));
            if (primaryImageLength >= 0)
                CollectionAssert.AreEqual(primaryImage, File.ReadAllBytes(paths.DatabasePath));
            Assert.AreEqual(evidence, File.ReadAllText(recoveryPath));
            CollectionAssert.AreEqual(configuration, File.ReadAllBytes(paths.DatabaseConfigPath));
            Assert.IsFalse(File.Exists(paths.DatabaseResetPendingPath));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
