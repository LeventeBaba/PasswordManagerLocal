namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Tags;

public sealed class DeletePasswordTagEndpointRequest
{
    public Guid Token { get; set; }
    public Guid PasswordTagId { get; set; }
}
