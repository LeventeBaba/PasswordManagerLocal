using PasswordManagerLocal.Common.Backend.Notifications;
using System.Threading.Channels;
using PasswordManagerLocal.Common.Backend.Abstractions.Notifications;

namespace PasswordManagerLocal.Common.Tests.Fakes.Hosting;

internal sealed class FakeSubscription : IBackendChangeSubscription
{
    private readonly Channel<BackendChangeDelivery> _channel;
    private readonly Action<FakeSubscription> _remove;
    private readonly object _writerGate = new();
    private int _disposed;

    public FakeSubscription(
        Guid? userId,
        int capacity,
        BackendChangeSubscriptionStart start,
        Action<FakeSubscription> remove)
    {
        UserId = userId;
        Start = start;
        _remove = remove;
        _channel = Channel.CreateBounded<BackendChangeDelivery>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false,
            AllowSynchronousContinuations = false
        });
    }

    public Guid? UserId { get; }
    public BackendChangeSubscriptionStart Start { get; }
    public IAsyncEnumerable<BackendChangeDelivery> ReadAllAsync(CancellationToken cancellationToken = default) =>
        _channel.Reader.ReadAllAsync(cancellationToken);


    public void Enqueue(BackendChangeDelivery delivery)
    {
        lock (_writerGate)
        {
            if (Volatile.Read(ref _disposed) != 0 || _channel.Writer.TryWrite(delivery))
                return;

            while (_channel.Reader.TryRead(out _))
            {
            }

            _channel.Writer.TryWrite(new BackendChangeDelivery(
                delivery.RuntimeInstanceId,
                delivery.Sequence,
                Notification: null,
                RequiresAuthoritativeRefresh: true));
        }
    }


    public ValueTask DisposeAsync()
    {
        Complete();
        return ValueTask.CompletedTask;
    }


    public void Complete()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        _remove(this);
        _channel.Writer.TryComplete();
    }
}
