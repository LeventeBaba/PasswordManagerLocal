using PasswordManagerLocal.Common.Contracts.Models.Notifications;

namespace PasswordManagerLocal.Common.Contracts.Abstractions.Notifications;

/// <summary>Optional runtime-client surface for push invalidations.</summary>
public interface IFrontendChangeStreamClient
{
    IAsyncEnumerable<FrontendChangeStreamEvent> ReadChangeStreamAsync(
        Guid? userId = null,
        CancellationToken cancellationToken = default);
}
