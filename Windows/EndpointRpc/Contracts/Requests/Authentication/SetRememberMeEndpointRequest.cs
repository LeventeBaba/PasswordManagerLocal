namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Authentication;

public sealed class SetRememberMeEndpointRequest
{
    public Guid Token { get; set; }
    public bool RememberMe { get; set; }
}
