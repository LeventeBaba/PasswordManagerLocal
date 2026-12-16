using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Sync.Discovery;
using PasswordManagerLocal.Common.Backend.Abstractions.Sync.Discovery;
using System.Net;
using System.Collections.Concurrent;

namespace PasswordManagerLocal.Common.Tests.Fakes.Discovery;

internal sealed class InProcessDiscoveryNetwork
{
    private readonly ConcurrentDictionary<string, InProcessDiscoveryPort> _ports = new();
    private readonly ConcurrentDictionary<string, byte> _blocked = new();
    public void BlockPair(string first, string second)
    {
        _blocked[Key(first, second)] = 0;
        _blocked[Key(second, first)] = 0;
    }


    private static string Key(string source, string destination) => source + "|" + destination;


    private bool CanDeliver(string source, string destination) => !_blocked.ContainsKey(Key(source, destination));


    public ILocalDiscoveryTransport CreatePort(string address)
    {
        var port = new InProcessDiscoveryPort(this, address);
        if (!_ports.TryAdd(address, port)) throw new InvalidOperationException("Duplicate discovery address.");
        return port;
    }


    internal async Task SendMulticastAsync(string address, byte[] payload, CancellationToken ct)
    {
        foreach (var pair in _ports)
            if (pair.Key != address && CanDeliver(address, pair.Key)) await pair.Value.ReceiveAsync(payload, address, ct);
    }


    internal Task SendUnicastAsync(string address, byte[] payload, IPEndPoint remoteEndpoint, CancellationToken ct) =>
        CanDeliver(address, remoteEndpoint.Address.ToString()) && _ports.TryGetValue(remoteEndpoint.Address.ToString(), out var target)
            ? target.ReceiveAsync(payload, address, ct) : Task.CompletedTask;
}
