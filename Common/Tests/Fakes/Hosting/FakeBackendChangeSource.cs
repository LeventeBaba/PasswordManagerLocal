using PasswordManagerLocal.Common.Backend.Notifications;
using System.Threading.Channels;
using PasswordManagerLocal.Common.Backend.Abstractions.Notifications;
using PasswordManagerLocal.Common.Core.Models.Notifications;

namespace PasswordManagerLocal.Common.Tests.Fakes.Hosting;

public sealed class FakeBackendChangeSource : IBackendChangeSource, IBackendChangePublisher
{
    private readonly object _gate = new();
    private readonly HashSet<FakeSubscription> _subscriptions = [];
    private BackendChangePosition _position;

    public FakeBackendChangeSource(Guid? runtimeInstanceId = null)
    {
        _position = new BackendChangePosition(runtimeInstanceId ?? Guid.NewGuid(), 0);
    }

    public BackendChangePosition CurrentPosition
    {
        get { lock (_gate) return _position; }
    }

    public int ActiveSubscriptionCount
    {
        get { lock (_gate) return _subscriptions.Count; }
    }

    public int TotalSubscriptionCount { get; private set; }

    public IReadOnlyList<Guid?> SubscribedUsers
    {
        get { lock (_gate) return _subscriptions.Select(subscription => subscription.UserId).ToArray(); }
    }

    public IBackendChangeSubscription Subscribe(Guid? userId = null, int capacity = 64)
    {
        if (userId == Guid.Empty)
            throw new ArgumentException("An empty user identity is invalid.", nameof(userId));
        if (capacity is < 1 or > 256)
            throw new ArgumentOutOfRangeException(nameof(capacity));

        lock (_gate)
        {
            var subscription = new FakeSubscription(
                userId,
                capacity,
                new BackendChangeSubscriptionStart(
                    _position.RuntimeInstanceId,
                    _position.Sequence,
                    RequiresAuthoritativeRefresh: true),
                RemoveSubscription);
            _subscriptions.Add(subscription);
            TotalSubscriptionCount++;
            return subscription;
        }
    }


    public FrontendChangeNotification? Publish(FrontendChangeScope scope, Guid? userId = null)
    {
        lock (_gate)
        {
            var notification = new FrontendChangeNotification(
                _position.RuntimeInstanceId,
                checked(_position.Sequence + 1),
                scope,
                userId,
                DateTimeOffset.UnixEpoch.AddTicks(_position.Sequence + 1));
            _position = new BackendChangePosition(notification.RuntimeInstanceId, notification.Sequence);
            var delivery = new BackendChangeDelivery(
                notification.RuntimeInstanceId,
                notification.Sequence,
                notification,
                RequiresAuthoritativeRefresh: false);

            foreach (var subscription in _subscriptions)
            {
                if (userId is null || subscription.UserId == userId)
                    subscription.Enqueue(delivery);
            }

            return notification;
        }
    }


    public void ReplaceRuntime(Guid? runtimeInstanceId = null)
    {
        lock (_gate)
        {
            _position = new BackendChangePosition(runtimeInstanceId ?? Guid.NewGuid(), 0);
            foreach (var subscription in _subscriptions.ToArray())
                subscription.Complete();
            _subscriptions.Clear();
        }
    }


    private void RemoveSubscription(FakeSubscription subscription)
    {
        lock (_gate)
            _subscriptions.Remove(subscription);
    }
}
