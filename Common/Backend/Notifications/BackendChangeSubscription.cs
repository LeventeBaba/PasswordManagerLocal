using System.Threading.Channels;
using PasswordManagerLocal.Common.Backend.Abstractions.Notifications;
using PasswordManagerLocal.Common.Contracts.Models.Notifications;

namespace PasswordManagerLocal.Common.Backend.Notifications;

internal sealed class BackendChangeSubscription : IBackendChangeSubscription
{
    private readonly Guid? _userId;
    private readonly Channel<BackendChangeDelivery> _channel;
    private readonly Action<BackendChangeSubscription> _onDispose;
    private readonly object _writerGate = new();
    private int _disposed;

    public BackendChangeSubscription(
        Guid? userId,
        int capacity,
        BackendChangeSubscriptionStart start,
        Action<BackendChangeSubscription> onDispose)
    {
        _userId = userId;
        Start = start;
        _onDispose = onDispose;
        _channel = Channel.CreateBounded<BackendChangeDelivery>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false,
            AllowSynchronousContinuations = false
        });
    }

    public BackendChangeSubscriptionStart Start { get; }

    public IAsyncEnumerable<BackendChangeDelivery> ReadAllAsync(CancellationToken cancellationToken = default) =>
        _channel.Reader.ReadAllAsync(cancellationToken);


    public void Enqueue(BackendChangeDelivery delivery)
    {
        if (delivery.Notification is { UserId: not null } notification &&
            _userId != notification.UserId)
        {
            return;
        }

        lock (_writerGate)
        {
            if (Volatile.Read(ref _disposed) != 0)
                return;
            if (_channel.Writer.TryWrite(delivery))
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


    public void EnqueueRuntimeReplacement(Guid runtimeInstanceId)
    {
        lock (_writerGate)
        {
            if (Volatile.Read(ref _disposed) != 0)
                return;

            var marker = new BackendChangeDelivery(
                runtimeInstanceId,
                Sequence: 0,
                Notification: null,
                RequiresAuthoritativeRefresh: true);
            if (_channel.Writer.TryWrite(marker))
                return;

            while (_channel.Reader.TryRead(out _))
            {
            }

            _channel.Writer.TryWrite(marker);
        }
    }


    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }


    private void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _onDispose(this);
        Complete();
    }


    public void Complete()
    {
        lock (_writerGate)
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
                _onDispose(this);
            _channel.Writer.TryComplete();
        }
    }
}
