using PasswordManagerLocal.Common.Contracts.Requests.Authentication;



namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests;

public sealed class LoginEndpointRequest
{
    public LoginRequest Request { get; set; } = new();
}
