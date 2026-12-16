using PasswordManagerLocal.Common.Core.Requests.Colors;



namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Colors;

public sealed class ExportCustomUserColorsToUserEndpointRequest
{
    public Guid SourceToken { get; set; }
    public ExportCustomUserColorsToUserRequest Request { get; set; } = new();
}
