using PasswordManagerLocal.Common.Core.Requests.Colors;



namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Colors;

public sealed class AddCustomUserColorsEndpointRequest
{
    public Guid Token { get; set; }
    public IReadOnlyList<NewCustomUserColorRequest> Requests { get; set; } = [];
}
