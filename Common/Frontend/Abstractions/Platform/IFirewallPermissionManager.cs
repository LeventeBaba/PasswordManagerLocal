using PasswordManagerLocal.Common.Frontend.Services.Firewall;

namespace PasswordManagerLocal.Common.Frontend.Abstractions.Platform;

public interface IFirewallPermissionManager
{
    Task<FirewallPermissionCheckResult> CheckAsync(CancellationToken ct = default);


    Task<FirewallPermissionCheckResult> RequestPermissionAsync(CancellationToken ct = default);
}
