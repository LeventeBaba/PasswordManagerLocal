using PasswordManagerLocal.Common.Core.Responses.Vault;



namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses;

public sealed class GetSavedPasswordsEndpointResponse
{
    public SavedPasswordsResponse Passwords { get; set; } = new();
}
