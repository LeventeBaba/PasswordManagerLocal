using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Internal.Revocation;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Runtime;

namespace PasswordManagerLocal.Common.Tests.TestInfrastructure.Services.TestDoubles;

internal sealed class FaultingControlledSyncService(int order) : ISyncControlledHostedService, ISyncRuntimeHealth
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
