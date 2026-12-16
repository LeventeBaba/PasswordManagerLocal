using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Internal.Revocation;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Runtime;

namespace PasswordManagerLocal.Common.Tests.TestInfrastructure.Services.TestDoubles;

internal sealed class FaultingPassiveRuntime : IPassiveSyncRuntime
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
