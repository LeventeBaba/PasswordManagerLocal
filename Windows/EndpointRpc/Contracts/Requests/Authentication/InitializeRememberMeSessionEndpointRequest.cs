namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Authentication;

public sealed class InitializeRememberMeSessionEndpointRequest
{
    public Guid UserId { get; set; }
}
