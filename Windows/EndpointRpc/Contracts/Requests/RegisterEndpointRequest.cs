using PasswordManagerLocal.Common.Contracts.Requests.Accounts;



namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests;

public sealed class RegisterEndpointRequest
{
    public RegistrationRequest Request { get; set; } = new();
}
