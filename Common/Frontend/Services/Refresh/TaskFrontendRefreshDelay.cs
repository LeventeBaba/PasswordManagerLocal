using PasswordManagerLocal.Common.Frontend.Abstractions.Refresh;

namespace PasswordManagerLocal.Common.Frontend.Services.Refresh;

public sealed class TaskFrontendRefreshDelay : IFrontendRefreshDelay
{
    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken) =>
        Task.Delay(delay, cancellationToken);
}
