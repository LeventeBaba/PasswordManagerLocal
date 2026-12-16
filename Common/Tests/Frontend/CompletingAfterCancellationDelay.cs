using System.Collections.Concurrent;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Frontend.Abstractions.Refresh;
using PasswordManagerLocal.Common.Frontend.Services.Refresh;

namespace PasswordManagerLocal.Common.Tests.Frontend;

internal sealed class CompletingAfterCancellationDelay : IFrontendRefreshDelay
{
    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Complete { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        Entered.TrySetResult();
        return Complete.Task;
    }
}
