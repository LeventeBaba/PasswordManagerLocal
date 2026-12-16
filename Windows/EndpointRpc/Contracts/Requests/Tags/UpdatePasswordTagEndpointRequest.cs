using PasswordManagerLocal.Common.Core.Requests.Tags;



namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Tags;

public sealed class UpdatePasswordTagEndpointRequest
{
    public Guid Token { get; set; }
    public UpdatePasswordTagRequest Request { get; set; } = null!;
}
