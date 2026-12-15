using PasswordManagerLocal.Common.Backend.Configuration;
using PasswordManagerLocal.Common.Backend.Hosting;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Models.Runtime;
using PasswordManagerLocal.Common.Tests.Fakes.Discovery;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Runtime;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using PasswordManagerLocal.Common.Core.Exceptions;
using PasswordManagerLocal.Common.Core.Exceptions.Database;
using static PasswordManagerLocal.Common.Tests.Backend.Hosting.BackendRuntimeTestSupport;

namespace PasswordManagerLocal.Common.Tests.Backend.Hosting;

[TestClass]
public sealed class BackendRuntimeDatabaseResetTests
{
    [TestMethod]
    public async Task BackgroundOnlyShutdownResetsInteractiveSensitiveStateWithoutResolvingEndpoints()
    {
        using var directory = new TemporaryDirectory();
        var endpointResolutions = 0;
        var resetter = new FakeInteractiveSensitiveStateResetter();
        var sessionState = new FakeInteractiveSessionStateService(isActive: false);
        var options = new BackendRuntimeOptions(
            new BackendStoragePaths(directory.Path),
            static () => new TestKeyProtector(),
            static () => new FakeLocalDiscoveryNetworkLease(),
            (_, _) => CreateHost(
                new DelegateInitializationService(_ => Task.CompletedTask),
                new FakeSyncRuntimeService(),
                () => endpointResolutions++,
                resetter,
                sessionState));
        var runtime = new BackendRuntime(options);

        await runtime.EnsureStartedAsync();
        await runtime.StopAsync();

        Assert.AreEqual(0, endpointResolutions);
        Assert.AreEqual(1, resetter.ResetCalls);
        Assert.IsFalse(sessionState.IsActive);
        Assert.AreEqual(BackendRuntimeState.Stopped, runtime.Snapshot.State);
        await runtime.DisposeAsync();
    }

    [TestMethod]
    public async Task FailedInteractiveSessionCreationResetsPartialInteractiveState()
    {
        using var directory = new TemporaryDirectory();
        var startFailure = new InvalidOperationException("interactive startup failed");
        var interactiveHostedService = new FakeInteractiveBackendHostedService
        {
            StartFailure = startFailure
        };
        var sessionState = new FakeInteractiveSessionStateService(isActive: false);
        var resetter = new FakeInteractiveSensitiveStateResetter();
        var options = new BackendRuntimeOptions(
            new BackendStoragePaths(directory.Path),
            static () => new TestKeyProtector(),
            static () => new FakeLocalDiscoveryNetworkLease(),
            (_, _) => CreateHost(
                new DelegateInitializationService(_ => Task.CompletedTask),
                new FakeSyncRuntimeService(),
                interactiveResetter: resetter,
                interactiveSessionState: sessionState,
                interactiveHostedService: interactiveHostedService));
        var runtime = new BackendRuntime(options);

        await runtime.EnsureStartedAsync();
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await runtime.OpenInteractiveSessionAsync());

        Assert.AreSame(startFailure, thrown);
        Assert.AreEqual(
            InteractiveSessionLifecycleState.None,
            runtime.InteractiveSessionSnapshot.State);
        Assert.IsFalse(sessionState.IsActive);
        Assert.AreEqual(1, resetter.ResetCalls);
        Assert.AreEqual(1, interactiveHostedService.StartCalls);
        Assert.AreEqual(1, interactiveHostedService.StopCalls);

        await runtime.DisposeAsync();
    }

    [TestMethod]
    [TestCategory("StorageAuxiliary")]
    [DataRow(BackendRuntimeFailureKind.DatabaseCompatibility)]
    [DataRow(BackendRuntimeFailureKind.DatabaseConfigurationInvalid)]
    [DataRow(BackendRuntimeFailureKind.DatabaseKeyUnavailable)]
    [DataRow(BackendRuntimeFailureKind.DatabaseUnreadable)]
    public async Task ResetAfterDatabaseRecoveryFailure_DeletesStorageOnlyAfterRequestAndRestarts(
        BackendRuntimeFailureKind kind)
    {
        using var directory = new TemporaryDirectory();
        var attempts = 0;
        DatabaseRecoveryRequiredException failure = kind switch
        {
            BackendRuntimeFailureKind.DatabaseCompatibility => new DatabaseVersionNotSupportedException(99, 1, 1),
            BackendRuntimeFailureKind.DatabaseConfigurationInvalid => new DatabaseConfigurationInvalidException(),
            BackendRuntimeFailureKind.DatabaseKeyUnavailable => new DatabaseKeyUnavailableException(),
            _ => new DatabaseUnreadableException()
        };
        var runtime = CreateRuntime(
            directory.Path,
            _ => ++attempts == 1
                ? Task.FromException(failure)
                : Task.CompletedTask,
            new FakeSyncRuntimeService(),
            out _);

        var paths = new BackendStoragePaths(directory.Path);
        var retainedPaths = new[]
        {
            paths.DatabasePath,
            paths.DatabaseWalPath,
            paths.DatabaseShmPath,
            paths.DatabaseJournalPath,
            paths.SchemaMigrationStagePath,
            paths.SchemaMigrationBackupPath,
            $"{paths.SchemaMigrationStagePath}-wal",
            $"{paths.SchemaMigrationBackupPath}-journal",
            $"{paths.DatabasePath}.sqlite3mc-migration.tmp",
            $"{paths.DatabasePath}.sqlcipher-migration.bak",
            $"{paths.DatabasePath}.sqlite3mc-migration.tmp-shm",
            $"{paths.DatabasePath}.sqlcipher-migration.bak-wal",
            paths.SchemaMigrationIntentPath,
            paths.SchemaMigrationConfigStagePath,
            paths.SchemaMigrationConfigBackupPath,
            paths.DatabaseConfigPath,
            $"{paths.DatabaseConfigPath}.tmp",
            $"{paths.DatabaseConfigPath}.123.tmp"
        };
        foreach (var path in retainedPaths)
        {
            await File.WriteAllTextAsync(path, "test");
        }

        await Assert.ThrowsAsync<DatabaseRecoveryRequiredException>(async () => await runtime.EnsureStartedAsync());
        Assert.AreEqual(kind, runtime.Snapshot.FailureKind);

        Assert.AreEqual("test", await File.ReadAllTextAsync(paths.DatabasePath));
        Assert.AreEqual("test", await File.ReadAllTextAsync(paths.DatabaseConfigPath));
        Assert.IsTrue(retainedPaths.All(File.Exists));
        await runtime.ResetDatabaseAndRestartAsync();

        Assert.AreEqual(BackendRuntimeState.Ready, runtime.Snapshot.State);
        Assert.IsFalse(File.Exists(paths.DatabasePath));
        Assert.IsFalse(File.Exists(paths.DatabaseWalPath));
        Assert.IsFalse(File.Exists(paths.DatabaseShmPath));
        Assert.IsFalse(File.Exists(paths.DatabaseJournalPath));
        Assert.IsFalse(File.Exists(paths.DatabaseConfigPath));
        Assert.IsFalse(File.Exists($"{paths.DatabaseConfigPath}.123.tmp"));
        Assert.IsTrue(retainedPaths.All(path => !File.Exists(path)));
        await runtime.DisposeAsync();
    }

    [TestMethod]
    public async Task RuntimeShutdownContinuesAfterInteractiveResetFailure()
    {
        using var directory = new TemporaryDirectory();
        var resetFailure = new InvalidOperationException("interactive reset failed");
        var resetter = new FakeInteractiveSensitiveStateResetter
        {
            ResetFailure = resetFailure
        };
        var syncRuntime = new FakeSyncRuntimeService();
        var calls = new List<string>();
        var coreService = new FakeBackendHostedService("core", calls);
        var options = new BackendRuntimeOptions(
            new BackendStoragePaths(directory.Path),
            static () => new TestKeyProtector(),
            static () => new FakeLocalDiscoveryNetworkLease(),
            (_, _) => CreateHost(
                new DelegateInitializationService(_ => Task.CompletedTask),
                syncRuntime,
                interactiveResetter: resetter,
                backendHostedService: coreService));
        var runtime = new BackendRuntime(options);
        await runtime.EnsureStartedAsync();

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await runtime.StopAsync());

        Assert.AreSame(resetFailure, thrown);
        Assert.AreEqual(1, syncRuntime.StopCalls);
        CollectionAssert.Contains(calls, "stop:core");
        Assert.AreEqual(BackendRuntimeState.Failed, runtime.Snapshot.State);
        Assert.AreEqual(BackendRuntimeFailureKind.ShutdownFailure, runtime.Snapshot.FailureKind);
        Assert.AreEqual(
            InteractiveSessionLifecycleState.CleanupFailed,
            runtime.InteractiveSessionSnapshot.State);

        await runtime.DisposeAsync();
    }

    [TestMethod]
    public async Task ResetWhileHealthy_IsRejected()
    {
        using var directory = new TemporaryDirectory();
        var runtime = CreateRuntime(
            directory.Path,
            _ => Task.CompletedTask,
            new FakeSyncRuntimeService(),
            out _);
        await runtime.EnsureStartedAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await runtime.ResetDatabaseAndRestartAsync());

        await runtime.DisposeAsync();
    }

    [TestMethod]
    [DataRow(0, BackendRuntimeFailureKind.DatabaseCompatibility)]
    [DataRow(1, BackendRuntimeFailureKind.DatabaseConfigurationInvalid)]
    [DataRow(2, BackendRuntimeFailureKind.DatabaseKeyUnavailable)]
    [DataRow(3, BackendRuntimeFailureKind.PlatformKeyUnavailable)]
    [DataRow(4, BackendRuntimeFailureKind.DatabaseUnreadable)]
    [DataRow(5, BackendRuntimeFailureKind.StorageUnavailable)]
    [DataRow(6, BackendRuntimeFailureKind.StorageUnavailable)]
    [DataRow(7, BackendRuntimeFailureKind.StartupFailure)]
    [DataRow(8, BackendRuntimeFailureKind.DatabaseUnreadable)]
    [TestCategory("Recovery")]
    public async Task StartupClassificationPreservesStorageAndSeparatesRetryFromReset(
        int failureCase, BackendRuntimeFailureKind expected)
    {
        using var directory = new TemporaryDirectory();
        Exception failure = failureCase switch
        {
            0 => new DatabaseVersionNotSupportedException(99, 13, 13),
            1 => new DatabaseConfigurationInvalidException(),
            2 => new DatabaseKeyUnavailableException(),
            3 => new KeyProtectorUnavailableException(KeyProtectorUnavailableReason.PlatformKeyStoreUnavailable),
            4 => new Microsoft.Data.Sqlite.SqliteException("structural corruption", 11),
            5 => new Microsoft.Data.Sqlite.SqliteException("busy", 5),
            6 => new IOException("storage temporarily unavailable"),
            7 => new InvalidOperationException("ordinary startup failure"),
            _ => new DatabaseUnreadableException()
        };
        var paths = new BackendStoragePaths(directory.Path);
        await File.WriteAllTextAsync(paths.DatabasePath, "protected data");
        await File.WriteAllTextAsync(paths.DatabaseConfigPath, "protected key");
        await using var runtime = CreateRuntime(directory.Path, _ => Task.FromException(failure),
            new FakeSyncRuntimeService(), out _);
        await Assert.ThrowsAsync<Exception>(() => runtime.EnsureStartedAsync());
        Assert.AreEqual(expected, runtime.Snapshot.FailureKind);
        Assert.AreEqual("protected data", await File.ReadAllTextAsync(paths.DatabasePath));
        Assert.AreEqual("protected key", await File.ReadAllTextAsync(paths.DatabaseConfigPath));
        Assert.IsFalse(File.Exists(paths.DatabaseResetPendingPath));
        if (!expected.RequiresDatabaseReset())
            await Assert.ThrowsAsync<InvalidOperationException>(() => runtime.ResetDatabaseAndRestartAsync());
    }

    [TestMethod]
    [TestCategory("Recovery")]
    [Timeout(20_000)]
    public async Task StorageLockFailureDoesNotDeleteOrMarkStorageForReset()
    {
        using var directory = new TemporaryDirectory();
        var paths = new BackendStoragePaths(directory.Path);
        await File.WriteAllTextAsync(paths.DatabasePath, "original");
        await File.WriteAllTextAsync(paths.DatabaseConfigPath, "key");
        using var storageLock = StorageFileLock.Acquire($"{paths.DatabaseConfigPath}.lock");
        var cleaner = new PasswordManagerLocal.Common.Backend.Persistence.BackendStorageCleaner(paths);
        await Assert.ThrowsAsync<IOException>(() => cleaner.DeleteDatabaseFilesAsync(CancellationToken.None));
        Assert.AreEqual("original", await File.ReadAllTextAsync(paths.DatabasePath));
        Assert.AreEqual("key", await File.ReadAllTextAsync(paths.DatabaseConfigPath));
        Assert.IsFalse(File.Exists(paths.DatabaseResetPendingPath));
    }

    [TestMethod]
    [TestCategory("Recovery")]
    public async Task CancelledResetWhileWaitingForStorageLockPreservesEveryFile()
    {
        using var directory = new TemporaryDirectory();
        var paths = new BackendStoragePaths(directory.Path);
        await File.WriteAllTextAsync(paths.DatabasePath, "original");
        await File.WriteAllTextAsync(paths.DatabaseConfigPath, "key");
        await using var runtime = CreateRuntime(directory.Path,
            _ => Task.FromException(new DatabaseUnreadableException()), new FakeSyncRuntimeService(), out _);
        await Assert.ThrowsAsync<DatabaseUnreadableException>(() => runtime.EnsureStartedAsync());
        using var storageLock = StorageFileLock.Acquire($"{paths.DatabaseConfigPath}.lock");
        using var cancellation = new CancellationTokenSource();
        var reset = runtime.ResetDatabaseAndRestartAsync(cancellation.Token);
        Assert.IsFalse(reset.IsCompleted);
        cancellation.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => reset);
        Assert.AreEqual("original", await File.ReadAllTextAsync(paths.DatabasePath));
        Assert.AreEqual("key", await File.ReadAllTextAsync(paths.DatabaseConfigPath));
        Assert.IsFalse(File.Exists(paths.DatabaseResetPendingPath));
        Assert.IsFalse(runtime.Snapshot.IsReady);
    }

    [TestMethod]
    [TestCategory("Recovery")]
    public async Task CancellationAfterDeletionWaitsForFreshStartupAndRejectsOverlappingReset()
    {
        using var directory = new TemporaryDirectory();
        var attempts = 0;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var runtime = CreateRuntime(directory.Path, async _ =>
        {
            if (++attempts == 1) throw new DatabaseUnreadableException();
            entered.SetResult();
            await release.Task;
        }, new FakeSyncRuntimeService(), out _);
        var paths = new BackendStoragePaths(directory.Path);
        await File.WriteAllTextAsync(paths.DatabasePath, "original");
        await Assert.ThrowsAsync<DatabaseUnreadableException>(() => runtime.EnsureStartedAsync());
        using var cancellation = new CancellationTokenSource();
        var reset = runtime.ResetDatabaseAndRestartAsync(cancellation.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        cancellation.Cancel();
        Assert.IsFalse(reset.IsCompleted, "An irreversible reset must remain observed after caller cancellation.");
        Assert.IsFalse(File.Exists(paths.DatabasePath));
        await Assert.ThrowsAsync<InvalidOperationException>(() => runtime.ResetDatabaseAndRestartAsync());
        release.SetResult();
        await reset;
        Assert.IsTrue(runtime.Snapshot.IsReady);
        Assert.AreEqual(2, attempts);
    }

    [TestMethod]
    [TestCategory("Recovery")]
    public async Task PartialDeletionBlocksRestartAndRequiresFreshExplicitReset()
    {
        using var directory = new TemporaryDirectory();
        var paths = new BackendStoragePaths(directory.Path);
        var attempts = 0;
        await using var runtime = CreateRuntime(directory.Path, _ => ++attempts == 1
            ? Task.FromException(new DatabaseUnreadableException()) : Task.CompletedTask,
            new FakeSyncRuntimeService(), out _);
        await File.WriteAllTextAsync(paths.DatabasePath, "original");
        await File.WriteAllTextAsync(paths.DatabaseConfigPath, "key");
        // A directory at a fixed file path is a real, portable deletion failure.
        Directory.CreateDirectory(paths.SchemaMigrationStagePath);
        await Assert.ThrowsAsync<DatabaseUnreadableException>(() => runtime.EnsureStartedAsync());
        await Assert.ThrowsAsync<DatabaseResetIncompleteException>(() => runtime.ResetDatabaseAndRestartAsync());
        Assert.IsFalse(runtime.Snapshot.IsReady);
        Assert.AreEqual(BackendRuntimeFailureKind.DatabaseResetIncomplete, runtime.Snapshot.FailureKind);
        Assert.IsFalse(File.Exists(paths.DatabasePath));
        Assert.AreEqual("key", await File.ReadAllTextAsync(paths.DatabaseConfigPath));
        Assert.AreEqual(0L, new FileInfo(paths.DatabaseResetPendingPath).Length);
        await Assert.ThrowsAsync<DatabaseResetIncompleteException>(() => runtime.EnsureStartedAsync());
        Assert.AreEqual(1, attempts, "No host may open surviving partially reset storage.");
        Directory.Delete(paths.SchemaMigrationStagePath);
        await runtime.ResetDatabaseAndRestartAsync();
        Assert.IsTrue(runtime.Snapshot.IsReady);
        Assert.IsFalse(File.Exists(paths.DatabaseResetPendingPath));
        Assert.IsFalse(File.Exists(paths.DatabaseConfigPath));
    }

    [TestMethod]
    [TestCategory("Recovery")]
    public async Task FailedFreshStartupKeepsNewStorageAndRetryDoesNotDeleteItAgain()
    {
        using var directory = new TemporaryDirectory();
        var paths = new BackendStoragePaths(directory.Path);
        var attempts = 0;
        await using var runtime = CreateRuntime(directory.Path, async _ =>
        {
            if (++attempts == 1) throw new DatabaseUnreadableException();
            if (attempts == 2)
            {
                await File.WriteAllTextAsync(paths.DatabasePath, "new protected database");
                await File.WriteAllTextAsync(paths.DatabaseConfigPath, "new protected key");
                throw new IOException("startup interrupted after fresh storage creation");
            }
        }, new FakeSyncRuntimeService(), out _);
        await Assert.ThrowsAsync<DatabaseUnreadableException>(() => runtime.EnsureStartedAsync());
        await Assert.ThrowsAsync<IOException>(() => runtime.ResetDatabaseAndRestartAsync());
        Assert.IsFalse(runtime.Snapshot.IsReady);
        Assert.AreEqual("new protected database", await File.ReadAllTextAsync(paths.DatabasePath));
        Assert.AreEqual("new protected key", await File.ReadAllTextAsync(paths.DatabaseConfigPath));
        await runtime.EnsureStartedAsync();
        Assert.IsTrue(runtime.Snapshot.IsReady);
        Assert.AreEqual("new protected database", await File.ReadAllTextAsync(paths.DatabasePath));
        Assert.AreEqual("new protected key", await File.ReadAllTextAsync(paths.DatabaseConfigPath));
    }

    [TestMethod]
    [TestCategory("Recovery")]
    public async Task StartupCleanupFailureBlocksBothRetryAndResetOnTheSameRuntime()
    {
        using var directory = new TemporaryDirectory();
        var paths = new BackendStoragePaths(directory.Path);
        await File.WriteAllTextAsync(paths.DatabasePath, "original");
        var options = new BackendRuntimeOptions(paths, static () => new TestKeyProtector(),
            static () => new FakeLocalDiscoveryNetworkLease(), (_, _) =>
            {
                var services = CreateHost(new DelegateInitializationService(_ =>
                    Task.FromException(new DatabaseUnreadableException())), new FakeSyncRuntimeService()).Services;
                return new BackendServiceHost(new FailingDisposalProvider(services));
            });
        var runtime = new BackendRuntime(options);
        await Assert.ThrowsAsync<AggregateException>(() => runtime.EnsureStartedAsync());
        Assert.AreEqual(BackendRuntimeFailureKind.ShutdownFailure, runtime.Snapshot.FailureKind);
        await Assert.ThrowsAsync<InvalidOperationException>(() => runtime.EnsureStartedAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => runtime.ResetDatabaseAndRestartAsync());
        Assert.AreEqual("original", await File.ReadAllTextAsync(paths.DatabasePath));
        Assert.IsFalse(File.Exists(paths.DatabaseResetPendingPath));
        await Assert.ThrowsAsync<InvalidOperationException>(() => runtime.DisposeAsync().AsTask());
    }

    private sealed class FailingDisposalProvider(IServiceProvider inner) : IServiceProvider, IAsyncDisposable
    {
        public object? GetService(Type serviceType) => inner.GetService(serviceType);
        public async ValueTask DisposeAsync()
        {
            if (inner is IAsyncDisposable disposable) await disposable.DisposeAsync();
            throw new IOException("Injected incomplete provider shutdown");
        }
    }
}
