using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;

using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Internal.Revocation;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

internal sealed class CallbackIncomingDeltaApplier(
    Func<NetworkDelta, CancellationToken, Task<NetworkDeltaApplyResult>> apply) : IIncomingDeltaApplierService
{
    public Task<NetworkDeltaApplyResult> ApplyAsync(NetworkDelta delta, CancellationToken ct = default) => apply(delta, ct);
}
