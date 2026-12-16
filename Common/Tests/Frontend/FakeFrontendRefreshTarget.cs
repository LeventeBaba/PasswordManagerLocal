using System.Collections.Concurrent;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Frontend.Abstractions.Refresh;
using PasswordManagerLocal.Common.Frontend.Services.Refresh;

namespace PasswordManagerLocal.Common.Tests.Frontend;

internal sealed class FakeFrontendRefreshTarget(FakeFrontendRefreshEndpointClient endpoints)
    : IFrontendRefreshTarget
{
    public FakeRefreshDispatcher Dispatcher { get; } = new();
    public bool IsActive { get; set; } = true;
    public Guid CurrentAuthenticationToken { get; set; }
    public Guid? CurrentUserId { get; set; }
    public IReadOnlyCollection<FrontendRefreshPage> VisiblePages { get; set; } = [];
    public bool CanRefresh { get; set; } = true;
    public bool FailRevalidation { get; set; }
    public string UnsavedText { get; set; } = string.Empty;
    public int RevalidationCount { get; private set; }

    public IReadOnlyCollection<FrontendRefreshPage> GetVisiblePages() => VisiblePages;


    public bool CanRefreshPage(FrontendRefreshPage page) => CanRefresh;


    public async Task<bool> RefreshPageAsync(
        FrontendRefreshPage page,
        FrontendChangeScope scopes,
        Func<bool> isCurrent,
        CancellationToken cancellationToken)
    {
        if (!isCurrent())
            return false;
        var result = await endpoints.RefreshAsync(page, scopes, cancellationToken);
        return result && isCurrent();
    }


    public Task<bool> RevalidateCurrentSessionAsync(
        Func<bool> isCurrent,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        RevalidationCount++;
        if (FailRevalidation)
            return Task.FromException<bool>(new InvalidOperationException("session status failed"));
        return Task.FromResult(isCurrent());
    }
}
