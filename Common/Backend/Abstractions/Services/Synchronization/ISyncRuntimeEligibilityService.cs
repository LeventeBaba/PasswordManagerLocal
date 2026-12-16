using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Models.Runtime;

namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;

public interface ISyncRuntimeEligibilityService
{
    Task<SyncRuntimeEligibilityResult> EvaluateAsync(CancellationToken ct = default);
}
