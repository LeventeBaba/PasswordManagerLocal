namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Passwords;

public sealed class GetSavedPasswordsEndpointRequest
{
    public Guid Token { get; set; }
}
