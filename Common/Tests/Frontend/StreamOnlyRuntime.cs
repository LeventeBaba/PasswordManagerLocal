using System.Runtime.CompilerServices;
using System.Threading.Channels;
using System.Collections.Concurrent;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Abstractions.Notifications;
using PasswordManagerLocal.Common.Core.Abstractions.Runtime;
using PasswordManagerLocal.Common.Frontend.Services.Refresh;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;

namespace PasswordManagerLocal.Common.Tests.Frontend;

internal sealed class StreamOnlyRuntime : IBackendRuntimeClient, IFrontendChangeStreamClient
{
    private readonly FakeFrontendRuntimeClient _inner = new();
    public Channel<StreamRegistration> Registrations { get; } = Channel.CreateUnbounded<StreamRegistration>();
    public BackendRuntimeSnapshot Snapshot => _inner.Snapshot;
    public event EventHandler<BackendRuntimeStateChangedEventArgs>? StateChanged
    { add => _inner.StateChanged += value; remove => _inner.StateChanged -= value; }
    public void SetReady(bool ready) => _inner.SetReady(ready);


    public Task ConnectAsync(CancellationToken token = default) => _inner.ConnectAsync(token);


    public Task WaitUntilReadyAsync(CancellationToken token = default) => _inner.WaitUntilReadyAsync(token);


    public Task ResetDatabaseAndRestartAsync(CancellationToken token = default) => _inner.ResetDatabaseAndRestartAsync(token);


    public ValueTask DisposeAsync() => _inner.DisposeAsync();


    public async IAsyncEnumerable<FrontendChangeStreamEvent> ReadChangeStreamAsync(Guid? userId = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var registration = new StreamRegistration(userId);
        Registrations.Writer.TryWrite(registration);
        try
        {
            await foreach (var item in registration.Events.Reader.ReadAllAsync(cancellationToken))
                yield return item;
        }
        finally
        {
            registration.CleanupEntered.TrySetResult();
            if (registration.CleanupRelease is { } release)
                await release.Task;
            registration.Cancelled.TrySetResult();
        }
    }
}
