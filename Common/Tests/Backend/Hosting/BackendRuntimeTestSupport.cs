using PasswordManagerLocal.Common.Backend.Notifications;
using PasswordManagerLocal.Common.Backend;
using PasswordManagerLocal.Common.Backend.Abstractions.Notifications;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Configuration;
using PasswordManagerLocal.Common.Backend.Hosting;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Tests.Fakes.Discovery;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Runtime;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using PasswordManagerLocal.Common.Core.Abstractions.Endpoints;

namespace PasswordManagerLocal.Common.Tests.Backend.Hosting;

internal static class BackendRuntimeTestSupport
{
    internal static BackendRuntime CreateRuntime(
        string directory,
        Func<CancellationToken, Task> initialize,
        FakeSyncRuntimeService syncRuntime,
        out Func<int> hostCreationCount)
    {
        var hostCreations = 0;
        var options = new BackendRuntimeOptions(
            new BackendStoragePaths(directory),
            static () => new TestKeyProtector(),
            static () => new FakeLocalDiscoveryNetworkLease(),
            (_, _) =>
            {
                Interlocked.Increment(ref hostCreations);
                return CreateHost(new DelegateInitializationService(initialize), syncRuntime);
            });
        hostCreationCount = () => Volatile.Read(ref hostCreations);
        return new BackendRuntime(options);
    }

    internal static BackendServiceHost CreateHost(
        IBackendInitializationService initialization,
        ISyncRuntimeService syncRuntime,
        Action? endpointsResolved = null,
        IInteractiveSensitiveStateResetter? interactiveResetter = null,
        IInteractiveSessionStateService? interactiveSessionState = null,
        IInteractiveBackendHostedService? interactiveHostedService = null,
        IBackendHostedService? backendHostedService = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(TimeProvider.System);
        services.AddSingleton<BackendChangeEventHub>();
        services.AddSingleton<IBackendChangePublisher>(provider => provider.GetRequiredService<BackendChangeEventHub>());
        services.AddSingleton<IBackendChangeSource>(provider => provider.GetRequiredService<BackendChangeEventHub>());
        services.AddSingleton<IBackendInitializationService>(initialization);
        services.AddSingleton<ISyncRuntimeService>(syncRuntime);
        services.AddTransient<IEndpoints>(provider =>
        {
            endpointsResolved?.Invoke();
            return new Endpoints(provider.GetRequiredService<IServiceScopeFactory>());
        });
        services.AddSingleton<IInteractiveSensitiveStateResetter>(
            interactiveResetter ?? new FakeInteractiveSensitiveStateResetter());

        services.AddSingleton<IInteractiveSessionStateService>(
            interactiveSessionState ?? new FakeInteractiveSessionStateService(isActive: false));

        if (interactiveHostedService is not null)
            services.AddSingleton<IInteractiveBackendHostedService>(interactiveHostedService);

        if (backendHostedService is not null)
            services.AddSingleton<IBackendHostedService>(backendHostedService);

        return new BackendServiceHost(services.BuildServiceProvider());
    }

    internal static async Task WaitForAsync(Func<bool> condition)
    {
        var timeout = DateTimeOffset.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTimeOffset.UtcNow >= timeout)
                Assert.Fail("The expected state was not reached.");

            await Task.Delay(10);
        }
    }

    internal sealed class DelegateInitializationService : IBackendInitializationService
    {
        private readonly Func<CancellationToken, Task> _initialize;

        public DelegateInitializationService(Func<CancellationToken, Task> initialize)
        {
            _initialize = initialize;
        }

        public Task InitializeAsync(CancellationToken cancellationToken = default) =>
            _initialize(cancellationToken);
    }

    internal sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"PasswordManagerLocal.Common.Testss.{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch
            {
            }
        }
    }
}
