using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Models.Notifications;
using System.Text;

namespace PasswordManagerLocal.Windows.Tests.IPC.ClientServer;

[TestClass]
public sealed class WindowsIpcNotificationClientTests
{
    [TestMethod]
    public async Task UnsolicitedNotificationDoesNotConsumeOrCompleteCorrelatedResponse()
    {
        await using var session = await IpcNotificationTestSession.CreateAsync();
        var registration = await session.Client.SendAsync(IpcOperationId.RegisterUiConnection);
        Assert.IsTrue(registration.IsSuccess);
        Assert.AreEqual(1, session.Registry.RegisteredSessionCount);
        var enabled = await session.ControlClient.SetChangeNotificationUserAsync(null, enabled: true);
        Assert.IsTrue(enabled.Accepted);

        var notification = new IpcChangeNotificationDto(
            Guid.NewGuid(),
            1,
            FrontendChangeScope.Passwords | FrontendChangeScope.UserProfile,
            DateTimeOffset.UtcNow,
            RequiresAuthoritativeRefresh: false);
        Assert.IsTrue(session.Registry.TryEnqueue(session.Client.ServerConnectionId!.Value, notification));
        var responseTask = session.Client.SendAsync(IpcOperationId.Ping);
        var response = await responseTask;

        Assert.IsTrue(response.IsSuccess);
        await using var notifications = session.Client.ReadChangeNotificationsAsync().GetAsyncEnumerator();
        Assert.IsTrue(await notifications.MoveNextAsync());
        Assert.AreEqual(notification.RuntimeInstanceId, notifications.Current.RuntimeInstanceId);
        Assert.AreEqual(notification.Sequence, notifications.Current.Sequence);
        Assert.AreEqual(notification.Scope, notifications.Current.Scope);
        Assert.IsFalse(notifications.Current.RequiresAuthoritativeRefresh);
    }


    [TestMethod]
    public async Task MalformedNotificationClosesClientWithPayloadSafeFailureAndNoCallback()
    {
        await using var session = await IpcNotificationTestSession.CreateAsync();
        const string privateMarker = "private-notification-payload-marker";
        var payload = Encoding.UTF8.GetBytes($"{{\"unknown\":\"{privateMarker}\"}}");
        await session.Pair.Server.WriteFrameAsync(new IpcFrame(
            new IpcFrameHeader(
                WindowsIpcProtocol.CurrentVersion,
                IpcMessageKind.Notification,
                                0,
                payload.Length),
            payload));

        await session.Client.Completion;

        Assert.IsNotNull(session.Client.TerminationFailure);
        Assert.IsFalse(session.Client.TerminationFailure!.ToString().Contains(privateMarker, StringComparison.Ordinal));
        await using var notifications = session.Client.ReadChangeNotificationsAsync().GetAsyncEnumerator();
        Assert.IsFalse(await notifications.MoveNextAsync());
    }


    [TestMethod]
    public async Task FailedNotificationWriteClosesConnectionWithoutExposingPayload()
    {
        await using var session = await IpcNotificationTestSession.CreateAsync();
        var registration = await session.Client.SendAsync(IpcOperationId.RegisterUiConnection);
        Assert.IsTrue(registration.IsSuccess);
        var enabled = await session.ControlClient.SetChangeNotificationUserAsync(null, enabled: true);
        Assert.IsTrue(enabled.Accepted);
        session.Pair.Server.FailNotificationWrites = true;
        var runtimeId = Guid.NewGuid();
        Assert.IsTrue(session.Registry.TryEnqueue(
            session.Client.ServerConnectionId!.Value,
            new IpcChangeNotificationDto(
                runtimeId,
                1,
                FrontendChangeScope.Everything,
                DateTimeOffset.UtcNow,
                RequiresAuthoritativeRefresh: true)));

        await session.Client.Completion;
        await session.ServerTask;

        Assert.IsNotNull(session.Server.TerminationFailure);
        Assert.IsFalse(session.Server.TerminationFailure!.ToString().Contains(
            runtimeId.ToString(),
            StringComparison.Ordinal));
    }


    [TestMethod]
    public async Task ClientCannotSendUnsolicitedNotificationFramesToServer()
    {
        await using var session = await IpcNotificationTestSession.CreateAsync();
        var serializer = new WindowsIpcSerializer();
        var runtimeId = Guid.NewGuid();
        var payload = serializer.Serialize(
            new IpcChangeNotificationDto(
                runtimeId,
                1,
                FrontendChangeScope.Passwords,
                DateTimeOffset.UtcNow,
                RequiresAuthoritativeRefresh: false),
            WindowsIpcJsonContext.Default.IpcChangeNotificationDto);
        await session.Pair.Client.WriteFrameAsync(new IpcFrame(
            new IpcFrameHeader(
                WindowsIpcProtocol.CurrentVersion,
                IpcMessageKind.Notification,
                                0,
                payload.Length),
            payload));

        await session.ServerTask;

        Assert.IsNotNull(session.Server.TerminationFailure);
        Assert.IsFalse(session.Server.TerminationFailure!.ToString().Contains(
            runtimeId.ToString(),
            StringComparison.Ordinal));
    }


    [TestMethod]
    public async Task NotificationStreamCancellationAndClientDisposalStopIteration()
    {
        await using var session = await IpcNotificationTestSession.CreateAsync();
        using var cancellation = new CancellationTokenSource();
        await using var notifications = session.Client
            .ReadChangeNotificationsAsync(cancellation.Token)
            .GetAsyncEnumerator();
        cancellation.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            await notifications.MoveNextAsync();
        });

        await session.Client.DisposeAsync();
        await using var afterDispose = session.Client.ReadChangeNotificationsAsync().GetAsyncEnumerator();
        Assert.IsFalse(await afterDispose.MoveNextAsync());
    }
}
