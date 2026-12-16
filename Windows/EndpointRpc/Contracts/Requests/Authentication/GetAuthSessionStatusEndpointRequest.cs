namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Authentication;

public sealed class GetAuthSessionStatusEndpointRequest
{
    public Guid Token { get; set; }
}
