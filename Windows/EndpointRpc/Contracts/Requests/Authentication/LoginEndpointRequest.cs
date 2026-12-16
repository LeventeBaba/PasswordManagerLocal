using PasswordManagerLocal.Common.Core.Requests.Authentication;



namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Authentication;

public sealed class LoginEndpointRequest
{
    public LoginRequest Request { get; set; } = new();
}
