using PasswordManagerLocal.Common.Backend.Models;

namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Recovery;

public interface IDatabaseHealthService
{
    Task<DatabaseHealthCheckResult> CheckAsync(CancellationToken ct = default);
}
