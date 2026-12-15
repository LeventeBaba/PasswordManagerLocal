using System.Threading.Channels;
using PasswordManagerLocal.Common.Backend.Abstractions.Notifications;
using PasswordManagerLocal.Common.Backend.Notifications;

namespace PasswordManagerLocal.Windows.Tests.IPC.Infrastructure;

internal sealed class RecordingBackendChangeSubscription : IBackendChangeSubscription
{
    private readonly Channel<BackendChangeDelivery> _channel = Channel.CreateUnbounded<BackendChangeDelivery>();
    private readonly Action<RecordingBackendChangeSubscription> _remove;
    private int _disposed;

    public RecordingBackendChangeSubscription(
        Guid? userId,
        BackendChangeSubscriptionStart start,
        Action<RecordingBackendChangeSubscription> remove)
    {
        UserId = userId;
        Start = start;
        _remove = remove;
    }

    public Guid? UserId { get; }
    public BackendChangeSubscriptionStart Start { get; }
    public IAsyncEnumerable<BackendChangeDelivery> ReadAllAsync(CancellationToken cancellationToken = default) =>
        _channel.Reader.ReadAllAsync(cancellationToken);


    public void Enqueue(BackendChangeDelivery delivery)
    {
        if (Volatile.Read(ref _disposed) == 0)
            _channel.Writer.TryWrite(delivery);
    }


    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _remove(this);
            _channel.Writer.TryComplete();
        }
        return ValueTask.CompletedTask;
    }
}
