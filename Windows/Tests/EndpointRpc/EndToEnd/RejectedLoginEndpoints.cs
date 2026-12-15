using PasswordManagerLocal.Common.Core.Requests.Authentication;
using PasswordManagerLocal.Windows.Tests.EndpointRpc.Infrastructure;

namespace PasswordManagerLocal.Windows.Tests.EndpointRpc.Dispatcher;

internal sealed class RejectedLoginEndpoints(Exception failure) : ThrowingRecordingEndpoints
{
    public override Task<Guid> LoginAsync(LoginRequest request, CancellationToken ct = default) =>
        Task.FromException<Guid>(failure);
}
