using PasswordManagerLocal.Common.Core.Requests.Passwords;



namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Passwords;

public sealed class AddNewPasswordEndpointRequest
{
    public Guid Token { get; set; }
    public NewPasswordRequest Request { get; set; } = new();
}
