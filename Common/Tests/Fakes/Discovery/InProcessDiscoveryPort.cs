using PasswordManagerLocal.Common.Backend.Sync.Discovery;
using PasswordManagerLocal.Common.Backend.Abstractions.Sync.Discovery;
using System.Net;

namespace PasswordManagerLocal.Common.Tests.Fakes.Discovery;

internal sealed class InProcessDiscoveryPort(InProcessDiscoveryNetwork network, string address) : ILocalDiscoveryTransport
{
    private Func<LocalDiscoveryDatagram, CancellationToken, Task>? _receiver;
    public Task StartAsync(Func<LocalDiscoveryDatagram, CancellationToken, Task> receiveHandler, CancellationToken ct = default)
    {
        _receiver = receiveHandler;
        return Task.CompletedTask;
    }


    public Task StopAsync(CancellationToken ct = default)
    {
        _receiver = null;
        return Task.CompletedTask;
    }


    public Task SendMulticastAsync(byte[] payload, CancellationToken ct = default) =>
        network.SendMulticastAsync(address, payload, ct);


    public Task SendUnicastAsync(byte[] payload, IPEndPoint remoteEndpoint, CancellationToken ct = default) =>
        network.SendUnicastAsync(address, payload, remoteEndpoint, ct);


    internal Task ReceiveAsync(byte[] payload, string sender, CancellationToken ct) =>
        _receiver?.Invoke(new LocalDiscoveryDatagram
        {
            Payload = payload.ToArray(), RemoteEndpoint = new IPEndPoint(IPAddress.Parse(sender), 26689)
        }, ct) ?? Task.CompletedTask;
}
