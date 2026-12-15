using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Android.Runtime.Hosting;
using PasswordManagerLocal.Common.Backend.Hosting;
using PasswordManagerLocal.Common.Backend.Models.Runtime;
using PasswordManagerLocal.Common.Tests.Fakes.Android;
using PasswordManagerLocal.Common.Tests.Fakes.BackgroundSync;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using PasswordManagerLocal.Common.Core.Abstractions.Endpoints;

namespace PasswordManagerLocal.Common.Tests.Android.Runtime;

public sealed class AndroidRuntimeServiceHostFixture : IDisposable
{
    public AndroidRuntimeServiceHostFixture(
        BackendTestHost backendTestHost,
        AndroidRuntimeServiceHost host,
        FakeBackendRuntime runtime,
        FakeBackendChangeSource changeSource,
        BackendRuntimeLifetimeCoordinator coordinator,
        FakeAndroidRuntimeCompositionFactory factory,
        FakeBackgroundSyncSettingsStore settings,
        FakeAndroidForegroundServiceController platform,
        FakeAndroidSecureStorageAvailability secureStorage,
        IEndpoints endpoints)
    {
        BackendTestHost = backendTestHost;
        Host = host;
        Runtime = runtime;
        ChangeSource = changeSource;
        Coordinator = coordinator;
        Factory = factory;
        Settings = settings;
        Platform = platform;
        SecureStorage = secureStorage;
        Endpoints = endpoints;
    }

    public BackendTestHost BackendTestHost { get; }
    public AndroidRuntimeServiceHost Host { get; }
    public FakeBackendRuntime Runtime { get; }
    public FakeBackendChangeSource ChangeSource { get; }
    public BackendRuntimeLifetimeCoordinator Coordinator { get; }
    public FakeAndroidRuntimeCompositionFactory Factory { get; }
    public FakeBackgroundSyncSettingsStore Settings { get; }
    public FakeAndroidForegroundServiceController Platform { get; }
    public FakeAndroidSecureStorageAvailability SecureStorage { get; }
    public IEndpoints Endpoints { get; }

    public void Dispose() => BackendTestHost.Dispose();

    internal static AndroidRuntimeServiceHostFixture Create(
        bool backgroundEnabled,
        bool secureStorageAvailable = true,
        IEndpoints? endpointOverride = null,
        FakeBackendChangeSource? changeSourceOverride = null)
    {
        var backendTestHost = new BackendTestHost();
        var endpoints = backendTestHost.Services.GetRequiredService<IEndpoints>();
        var runtime = new FakeBackendRuntime(endpointOverride ?? endpoints);
        runtime.SetSyncSnapshot(new SyncRuntimeSnapshot(SyncRuntimeState.Running, null)); // The ordinary fixture models active synchronization work.
        var changeSource = changeSourceOverride ?? new FakeBackendChangeSource();
        runtime.ChangeSource = changeSource;
        var coordinator = new BackendRuntimeLifetimeCoordinator(runtime);
        var composition = new BackendRuntimeComposition(runtime, coordinator, "test-data");
        var factory = new FakeAndroidRuntimeCompositionFactory(() => composition);
        var settings = new FakeBackgroundSyncSettingsStore(backgroundEnabled);
        var platform = new FakeAndroidForegroundServiceController();
        var secureStorage = new FakeAndroidSecureStorageAvailability
        {
            IsAvailable = secureStorageAvailable
        };
        var host = new AndroidRuntimeServiceHost(factory, settings, platform, secureStorage);
        return new AndroidRuntimeServiceHostFixture(
            backendTestHost,
            host,
            runtime,
            changeSource,
            coordinator,
            factory,
            settings,
            platform,
            secureStorage,
            endpoints);
    }
}
