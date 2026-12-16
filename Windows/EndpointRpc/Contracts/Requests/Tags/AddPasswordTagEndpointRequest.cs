using PasswordManagerLocal.Common.Core.Requests.Tags;



namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Tags;

public sealed class AddPasswordTagEndpointRequest
{
    public Guid Token { get; set; }
    public NewPasswordTagRequest Request { get; set; } = new();
}
