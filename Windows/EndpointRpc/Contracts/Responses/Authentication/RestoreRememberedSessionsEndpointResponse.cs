namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Authentication;

public sealed class RestoreRememberedSessionsEndpointResponse
{
    public IReadOnlyList<Guid> Tokens { get; set; } = [];
}
