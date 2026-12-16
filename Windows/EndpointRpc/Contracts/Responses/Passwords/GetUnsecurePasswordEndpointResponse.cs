namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Passwords;

public sealed class GetUnsecurePasswordEndpointResponse
{
    public byte[] Password { get; set; } = [];
}
