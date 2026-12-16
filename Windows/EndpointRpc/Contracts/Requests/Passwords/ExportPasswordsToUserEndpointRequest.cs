using PasswordManagerLocal.Common.Core.Requests.Passwords;



namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Passwords;

public sealed class ExportPasswordsToUserEndpointRequest
{
    public Guid SourceToken { get; set; }
    public ExportPasswordsToUserRequest Request { get; set; } = new();
}
