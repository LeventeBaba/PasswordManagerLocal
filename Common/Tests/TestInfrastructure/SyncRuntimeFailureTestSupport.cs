using PasswordManagerLocal.Common.Backend.Internal.Enrollment;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Services;
using PasswordManagerLocal.Common.Backend.Sync.Discovery;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Internal.Revocation;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;
using PasswordManagerLocal.Common.Tests.Fakes.Devices;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Control;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Runtime;

namespace PasswordManagerLocal.Common.Tests.TestInfrastructure;

internal static class SyncRuntimeFailureTestSupport
{
    internal sealed class PassiveRuntime : IPassiveSyncRuntime
    {
        public bool IsHealthy { get; set; }
        public int Starts { get; private set; }
        public int Stops { get; private set; }
        public int FailuresRemaining { get; set; }
        public bool FailStop { get; set; }
        public Task StartAsync(CancellationToken ct = default)
        {
            Starts++; IsHealthy = true;
            if (FailuresRemaining-- > 0) throw new IOException("Injected partial passive startup failure.");
            return Task.CompletedTask;
        }
        public Task StopAsync(CancellationToken ct = default)
        {
            Stops++;
            if (FailStop) throw new IOException("Injected uncertain passive ownership.");
            IsHealthy = false; return Task.CompletedTask;
        }
    }

    internal sealed class Fixture : IDisposable
    {
        public FakeSyncRuntimeEligibilityService Eligibility { get; } = new();
        public FakeDeviceIdentityService Identity { get; } = new() { IsSyncOn = false };
        public RevocationDeliveryActivity Activity { get; } = new();
        public FakeRevocationDeliveryService Delivery { get; } = new();
        public FaultingService[] Services { get; } = Enumerable.Range(0, 4).Select(index => new FaultingService(index * 10)).ToArray();
        public SyncRuntimeService Runtime { get; }
        private readonly ServiceProvider _provider;
        public Fixture(IPassiveSyncRuntime? passive = null)
        {
            var services = new ServiceCollection();
            services.AddSingleton<ISyncRuntimeEligibilityService>(Eligibility);
            services.AddSingleton<IRevocationDeliveryActivity>(Activity);
            services.AddSingleton<IRevocationDeliveryService>(Delivery);
            _provider = services.BuildServiceProvider();
            Runtime = new SyncRuntimeService(_provider.GetRequiredService<IServiceScopeFactory>(), Identity,
                new EnrollmentRuntimeState(), new FakeSyncDeviceIdentityService(), new DiscoveredDeviceEndpointRegistry(),
                new FakeDeviceSyncTaskService(), Services, passive: passive);
        }
        public void Dispose() => _provider.Dispose();
    }

    internal sealed class FaultingService(int order) : ISyncControlledHostedService, ISyncRuntimeHealth
    {
        public int StartOrder => order;
        public int Starts { get; private set; }
        public int Stops { get; private set; }
        public int FailuresRemaining { get; set; }
        public bool FailStop { get; set; }
        public bool IsHealthy { get; set; }
        public int MaximumConcurrentStarts { get; private set; }
        private int _starting;
        public TaskCompletionSource? StartEntered { get; set; }
        public Task? StartRelease { get; set; }
        public TaskCompletionSource? StopEntered { get; set; }
        public Task? StopRelease { get; set; }
        public async Task StartAsync(CancellationToken ct)
        {
            var active = Interlocked.Increment(ref _starting);
            MaximumConcurrentStarts = Math.Max(active, MaximumConcurrentStarts);
            try
            {
                Starts++;
                StartEntered?.TrySetResult();
                if (StartRelease is not null) await StartRelease.WaitAsync(ct);
                await Task.Yield();
                if (FailuresRemaining-- > 0) throw new IOException("temporary controlled-service failure");
                IsHealthy = true;
            }
            finally { Interlocked.Decrement(ref _starting); }
        }
        public async Task StopAsync(CancellationToken ct)
        {
            Stops++;
            StopEntered?.TrySetResult();
            if (StopRelease is not null) await StopRelease.WaitAsync(ct);
            if (FailStop) throw new IOException("uncertain resource ownership");
            IsHealthy = false;
        }
    }
}
