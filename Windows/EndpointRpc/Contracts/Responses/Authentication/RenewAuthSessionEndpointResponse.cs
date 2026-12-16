namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Authentication;

public sealed class RenewAuthSessionEndpointResponse
{
    public Guid RenewedToken { get; set; }
}
