using System.Collections.Concurrent;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Frontend.Abstractions.Refresh;
using PasswordManagerLocal.Common.Frontend.Services.Refresh;

namespace PasswordManagerLocal.Common.Tests.Frontend;

internal sealed class FakeChangeHintSource(Guid sourceRuntimeId) : IFrontendChangeHintSource
{
    public event Action<FrontendChangeStreamDelivery>? ChangeHintReceived;

    public void Publish(long sequence, FrontendChangeScope scope, Guid? userId = null) =>
        ChangeHintReceived?.Invoke(new FrontendChangeStreamDelivery(
            sourceRuntimeId,
            sequence,
            new FrontendChangeNotification(sourceRuntimeId, sequence, scope, userId, DateTimeOffset.UnixEpoch),
            RequiresAuthoritativeRefresh: false));


    public void PublishMarker(long sequence, Guid runtimeId) =>
        ChangeHintReceived?.Invoke(new FrontendChangeStreamDelivery(
            runtimeId,
            sequence,
            Notification: null,
            RequiresAuthoritativeRefresh: true));
}
