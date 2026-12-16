namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Authentication;

public sealed class LogoutEndpointRequest
{
    public Guid Token { get; set; }
}
