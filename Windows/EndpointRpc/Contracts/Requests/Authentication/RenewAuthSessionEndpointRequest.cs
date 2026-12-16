namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Authentication;

public sealed class RenewAuthSessionEndpointRequest
{
    public Guid Token { get; set; }
}
