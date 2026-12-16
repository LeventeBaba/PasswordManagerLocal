using PasswordManagerLocal.Common.Core.Requests.Passwords;



namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Passwords;

public sealed class UpdatePasswordEndpointRequest
{
    public Guid Token { get; set; }
    public UpdatePasswordRequest Request { get; set; } = null!;
}
