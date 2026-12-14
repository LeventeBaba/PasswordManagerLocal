using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Configuration;
using PasswordManagerLocal.Common.Backend.Repositories;
using PasswordManagerLocal.Common.Backend;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Devices;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Persistence;

namespace PasswordManagerLocal.Common.Profiling;

internal sealed class InventoryProfilingRun(ProfilingOptions options)
{
    internal async Task<ProfilingReport> RunAsync(CancellationToken ct)
    {
        var startedAt = DateTimeOffset.UtcNow;
        var fixture = new InventoryFixture(options.Dataset);
        using var local = new FixtureDeviceIdentity(fixture.NextId(), fixture.NextId(), InventoryFixture.FixtureTime);
        using var peer = new FixtureDeviceIdentity(fixture.NextId(), fixture.NextId(), InventoryFixture.FixtureTime);
        using var environment = new ProfilingEnvironment();
        var directory = Directory.CreateTempSubdirectory("pml-profiling-");

        try
        {
            var services = new ServiceCollection()
                .AddPasswordManagerLocalBackend(new BackendStoragePaths(directory.FullName), environment, environment, environment);
            services.Replace(ServiceDescriptor.Singleton<IDeviceIdentityService>(local));

            await using var provider = services.BuildServiceProvider();
            Console.WriteLine($"Preparing an isolated {options.Dataset.Name} vault.");
            await provider.GetRequiredService<IBackendInitializationService>().InitializeAsync(ct);
            HashSet<string> expectedUsers;
            using (var scope = provider.CreateScope())
                expectedUsers = await fixture.SeedAsync(scope.ServiceProvider, local, peer, ct);

            var results = new List<ProfilingReport.InventoryResult>();
            if (options.Scenario is "Inventory" or "SnapshotInventory")
            {
                results.Add(await MeasureAsync("SnapshotInventory",
                    async () =>
                    {
                        using var scope = provider.CreateScope();
                        return await scope.ServiceProvider.GetRequiredService<IUserSnapshotAntiEntropyService>()
                            .BuildInventoryAsync(peer.LocalDeviceId, ct);
                    },
                    inventory => ValidateInventory(inventory.Users.Select(user => (user.UserId, user.Revisions.Count)),
                        expectedUsers, options.Dataset.SnapshotsPerUser), expectedUsers.Count, ct));
            }

            if (options.Scenario is "Inventory" or "ControlInventory")
            {
                results.Add(await MeasureAsync("ControlInventory",
                    async () =>
                    {
                        using var scope = provider.CreateScope();
                        return await scope.ServiceProvider.GetRequiredService<IUserControlOperationAntiEntropyService>()
                            .BuildInventoryAsync(peer.LocalDeviceId, ct);
                    },
                    inventory => ValidateInventory(inventory.Users.Select(user => (user.UserId, user.Operations.Count)),
                        expectedUsers, options.Dataset.ControlOperationsPerUser), expectedUsers.Count, ct));
            }

            return new ProfilingReport(options.Scenario, options.Dataset,
                RuntimeFeature.IsDynamicCodeSupported ? "Managed" : "NativeAot",
                RuntimeInformation.FrameworkDescription, RuntimeInformation.OSDescription,
                RuntimeInformation.ProcessArchitecture.ToString(), startedAt, Environment.ProcessId,
                options.Warmup, options.Iterations, options.Traced, results);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            directory.Delete(recursive: true);
        }
    }

    private async Task<ProfilingReport.InventoryResult> MeasureAsync<T>(
        string name, Func<Task<T>> buildInventory, Func<T, int> validate, int users, CancellationToken ct)
    {
        Console.WriteLine($"Running {name} with {options.Warmup} warmups and {options.Iterations} timed iterations.");
        for (var index = 0; index < options.Warmup; index++)
        {
            ct.ThrowIfCancellationRequested();
            validate(await buildInventory());
        }

        var samples = new double[options.Iterations];
        for (var index = 0; index < samples.Length; index++)
        {
            ct.ThrowIfCancellationRequested();
            var start = Stopwatch.GetTimestamp();
            var inventory = await buildInventory();
            samples[index] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            validate(inventory);
        }

        ct.ThrowIfCancellationRequested();
        var (measuredInventory, reads) = await SqliteReadMeasurement.CaptureAsync(buildInventory);
        var entries = validate(measuredInventory);
        var sorted = samples.Order().ToArray();
        var median = (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
        var p95Index = (int)Math.Ceiling(sorted.Length * 0.95) - 1;
        return new ProfilingReport.InventoryResult(name, users, entries, sorted[0], median,
            sorted[p95Index], sorted[^1], samples, reads);
    }

    private static int ValidateInventory(IEnumerable<(string UserId, int Entries)> inventory,
        HashSet<string> expectedUsers, int expectedEntriesPerUser)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (userId, entries) in inventory)
        {
            if (!expectedUsers.Contains(userId) || !seen.Add(userId) || entries != expectedEntriesPerUser)
                throw new InvalidDataException("The inventory did not match the fixture's user and entry counts.");
        }

        if (seen.Count != expectedUsers.Count)
            throw new InvalidDataException("The inventory omitted a user linked to the profiling peer.");

        return seen.Count * expectedEntriesPerUser;
    }
}
