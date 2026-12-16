using System.Collections.Concurrent;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Frontend.Abstractions.Refresh;
using PasswordManagerLocal.Common.Frontend.Services.Refresh;

namespace PasswordManagerLocal.Common.Tests.Frontend;

internal sealed class FakeRefreshDispatcher : IFrontendRefreshDispatcher
{
    public int DispatchCount { get; private set; }

    public Task<T> InvokeAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        DispatchCount++;
        return operation();
    }
}
