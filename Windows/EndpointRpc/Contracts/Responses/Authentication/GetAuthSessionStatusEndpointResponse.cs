using PasswordManagerLocal.Common.Core.Responses;



namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Authentication;

public sealed class GetAuthSessionStatusEndpointResponse
{
    public AuthSessionStatusResponse Status { get; set; } = new();
}
