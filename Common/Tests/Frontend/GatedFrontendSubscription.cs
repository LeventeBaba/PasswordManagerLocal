using System.Runtime.CompilerServices;
using System.Threading.Channels;
using System.Collections.Concurrent;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Abstractions.Notifications;
using PasswordManagerLocal.Common.Core.Abstractions.Notifications;
using PasswordManagerLocal.Common.Frontend.Services.Refresh;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;

namespace PasswordManagerLocal.Common.Tests.Frontend;

internal sealed class GatedFrontendSubscription : IFrontendChangeNotificationSubscription
{
    private readonly IBackendChangeSubscription _inner;
    private readonly bool _gateDelivery;
    private readonly object _disposeGate = new();
    private Task? _disposeTask;
    private int _unsubscribed;

    public GatedFrontendSubscription(IBackendChangeSubscription inner, bool gateDelivery)
    {
        _inner = inner;
        _gateDelivery = gateDelivery;
        Start = new FrontendChangeStreamStart(
            inner.Start.RuntimeInstanceId,
            inner.Start.Sequence,
            inner.Start.RequiresAuthoritativeRefresh);
    }

    public FrontendChangeStreamStart Start { get; }
    public TaskCompletionSource DeliveryEntered { get; } = new(
        TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource ReleaseDelivery { get; } = new(
        TaskCreationOptions.RunContinuationsAsynchronously);

    public async IAsyncEnumerable<FrontendChangeStreamDelivery> ReadAllAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var readToken = _gateDelivery ? CancellationToken.None : cancellationToken;
        await foreach (var delivery in _inner.ReadAllAsync(readToken).ConfigureAwait(false))
        {
            if (_gateDelivery)
            {
                DeliveryEntered.TrySetResult();
                await ReleaseDelivery.Task.ConfigureAwait(false);
            }

            yield return new FrontendChangeStreamDelivery(
                delivery.RuntimeInstanceId,
                delivery.Sequence,
                delivery.Notification,
                delivery.RequiresAuthoritativeRefresh);
        }
    }


    public void Unsubscribe()
    {
        if (Interlocked.Exchange(ref _unsubscribed, 1) != 0)
            return;
        lock (_disposeGate)
            _disposeTask = _inner.DisposeAsync().AsTask();
    }


    public async ValueTask DisposeAsync()
    {
        Unsubscribe();
        Task? dispose;
        lock (_disposeGate)
            dispose = _disposeTask;
        if (dispose is not null)
            await dispose.ConfigureAwait(false);
    }
}
