using PasswordManagerLocal.Common.Contracts.Requests.Passwords;



namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests;

public sealed class AddNewPasswordEndpointRequest
{
    public Guid Token { get; set; }
    public NewPasswordRequest Request { get; set; } = new();
}
