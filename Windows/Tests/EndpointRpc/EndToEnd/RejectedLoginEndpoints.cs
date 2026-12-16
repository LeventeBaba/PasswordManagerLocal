using PasswordManagerLocal.Common.Core.Requests.Authentication;
using PasswordManagerLocal.Windows.Tests.Fakes.EndpointRpc.Endpoints;

namespace PasswordManagerLocal.Windows.Tests.EndpointRpc.EndToEnd;

internal sealed class RejectedLoginEndpoints(Exception failure) : ThrowingRecordingEndpoints
{
    public override Task<Guid> LoginAsync(LoginRequest request, CancellationToken ct = default) =>
        Task.FromException<Guid>(failure);
}
