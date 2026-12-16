using PasswordManagerLocal.Common.Core.Requests.Authentication;



namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Authentication;

public sealed class ChangeMasterPasswordEndpointRequest
{
    public MasterPasswordChangeRequest Request { get; set; } = null!;
}
