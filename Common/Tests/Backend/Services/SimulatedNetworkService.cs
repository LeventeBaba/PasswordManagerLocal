using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

internal sealed class SimulatedNetworkService : ISyncControlledHostedService, ISyncRuntimeHealth
{
    public int StartOrder => 20;
    public int Starts { get; private set; }
    public bool IsHealthy { get; set; }
    public Task StartAsync(CancellationToken ct) { Starts++; IsHealthy = true; return Task.CompletedTask; }


    public Task StopAsync(CancellationToken ct) { IsHealthy = false; return Task.CompletedTask; }
}
