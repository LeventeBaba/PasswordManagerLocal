using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Abstractions.Runtime;
using PasswordManagerLocal.Common.Frontend.Localization;
using PasswordManagerLocal.Common.Frontend.ViewModels;
using PasswordManagerLocal.Common.Frontend.ViewModels.Shell;

namespace PasswordManagerLocal.Common.Tests.Frontend.ViewModels;

internal sealed class ReadyRuntime : IBackendRuntimeClient
{
    public TaskCompletionSource Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public BackendRuntimeSnapshot Snapshot { get; } = new(BackendRuntimeState.Ready,
        BackendRuntimeFailureKind.None, null, DateTimeOffset.UtcNow);
    public event EventHandler<BackendRuntimeStateChangedEventArgs>? StateChanged { add { } remove { } }
    public Task ConnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;


    public Task WaitUntilReadyAsync(CancellationToken cancellationToken = default) => Ready.Task;


    public Task ResetDatabaseAndRestartAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();


    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
