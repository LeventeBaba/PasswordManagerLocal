using PasswordManagerLocal.Windows.EndpointRpc.Contracts;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses;

namespace PasswordManagerLocal.Windows.EndpointRpc.Client.Exceptions;

public sealed class EndpointRpcRemoteException : Exception
{
    public EndpointRpcRemoteException(EndpointRpcErrorResponse error)
        : base(error?.SafeMessage)
    {
        Error = error ?? throw new ArgumentNullException(nameof(error));
    }

    public EndpointRpcErrorResponse Error { get; }
}
