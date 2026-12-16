using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Models.Notifications;
using PasswordManagerLocal.Common.Core.Abstractions.Notifications;
using PasswordManagerLocal.Windows.EndpointRpc.Client.Abstractions;
using PasswordManagerLocal.Windows.Tests.Fakes.EndpointRpc.Transport;

namespace PasswordManagerLocal.Windows.Tests.Frontend.Refresh;

internal sealed class UiRefreshStreamAgent : IEndpointRpcAgentConnection, IFrontendChangeStreamClient
{
    private readonly FakeEndpointRpcAgentConnection _control = new();
    private readonly object _gate = new();
    private readonly Dictionary<Guid, Channel<FrontendChangeStreamEvent>> _readers = new();
    private readonly Guid _runtime = Guid.NewGuid();
    private long _sequence;
    private int _readerCount;
    public int ReaderCount => Volatile.Read(ref _readerCount);
    public TaskCompletionSource<Guid> AuthenticatedStreamStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public bool IsConnected => _control.IsConnected;
    public long ConnectionGeneration => _control.ConnectionGeneration;
    public Task Completion => _control.Completion;
    public Task<bool> EnsureConnectedAsync(CancellationToken token = default) => _control.EnsureConnectedAsync(token);


    public Task DisconnectAsync(CancellationToken token = default) => _control.DisconnectAsync(token);


    public Task<bool> PrepareForReplacementAsync(CancellationToken token = default) => _control.PrepareForReplacementAsync(token);


    public Task<AgentStatusDto> GetAgentStatusAsync(CancellationToken token = default) => _control.GetAgentStatusAsync(token);


    public Task<BackendRuntimeStatusDto> GetBackendRuntimeStatusAsync(CancellationToken token = default) => _control.GetBackendRuntimeStatusAsync(token);


    public Task<DatabaseResetResultDto> ResetDatabaseAsync(CancellationToken token = default) => _control.ResetDatabaseAsync(token);


    public ValueTask DisposeAsync() => _control.DisposeAsync();


    public async IAsyncEnumerable<FrontendChangeStreamEvent> ReadChangeStreamAsync(Guid? userId = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var id = Guid.NewGuid();
        var channel = Channel.CreateBounded<FrontendChangeStreamEvent>(64);
        FrontendChangeStreamEvent connected;
        lock (_gate)
        {
            _readers[id] = channel;
            Volatile.Write(ref _readerCount, _readers.Count);
            // Registration and its Connected watermark describe one atomic point.
            connected = new(FrontendChangeStreamEventKind.Connected, _runtime, _sequence,
                FrontendChangeScope.Everything, RequiresAuthoritativeRefresh: true);
        }
        try
        {
            if (userId is { } selected)
                AuthenticatedStreamStarted.TrySetResult(selected);
            yield return connected;
            await foreach (var item in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
                yield return item;
        }
        finally
        {
            lock (_gate)
            {
                _readers.Remove(id);
                Volatile.Write(ref _readerCount, _readers.Count);
            }
            channel.Writer.TryComplete();
        }
    }


    public FrontendChangeStreamEvent Deliver(FrontendChangeStreamEventKind kind, FrontendChangeScope scope)
    {
        lock (_gate)
        {
            var item = new FrontendChangeStreamEvent(kind, _runtime, ++_sequence, scope,
                kind != FrontendChangeStreamEventKind.Change);
            foreach (var reader in _readers.Values)
                Assert.IsTrue(reader.Writer.TryWrite(item));
            return item;
        }
    }
}
