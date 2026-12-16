using System.Runtime.CompilerServices;
using System.Threading.Channels;
using System.Collections.Concurrent;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Abstractions.Notifications;
using PasswordManagerLocal.Common.Frontend.Services.Refresh;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;

namespace PasswordManagerLocal.Common.Tests.Frontend;

internal sealed class FakeFrontendChangeNotificationClient : IFrontendChangeNotificationClient
{
    private FakeBackendChangeSource _source;

    public FakeFrontendChangeNotificationClient(FakeBackendChangeSource source) =>
        _source = source;

    public event EventHandler? ChangeSourceChanged;
    public bool GateNextDelivery { get; init; }
    public GatedFrontendSubscription? LastSubscription { get; private set; }

    public IFrontendChangeNotificationSubscription SubscribeChangeNotifications(
        Guid? userId = null,
        int capacity = 64)
    {
        var inner = _source.Subscribe(userId, capacity);
        var subscription = new GatedFrontendSubscription(inner, GateNextDelivery);
        LastSubscription = subscription;
        return subscription;
    }


    public void ReplaceSource(FakeBackendChangeSource source)
    {
        _source = source;
        ChangeSourceChanged?.Invoke(this, EventArgs.Empty);
    }
}
