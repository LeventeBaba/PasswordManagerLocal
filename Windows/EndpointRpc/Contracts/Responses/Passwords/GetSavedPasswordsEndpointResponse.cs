using PasswordManagerLocal.Common.Core.Responses.Vault;



namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Passwords;

public sealed class GetSavedPasswordsEndpointResponse
{
    public SavedPasswordsResponse Passwords { get; set; } = new();
}
