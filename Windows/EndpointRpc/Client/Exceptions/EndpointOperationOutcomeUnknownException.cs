using PasswordManagerLocal.Windows.EndpointRpc.Contracts;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses;

namespace PasswordManagerLocal.Windows.EndpointRpc.Client.Exceptions;

public sealed class EndpointOperationOutcomeUnknownException : Exception, PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IOperationOutcomeUnknown
{
    public EndpointOperationOutcomeUnknownException(
        EndpointOperationId operationId,
        bool requiresProcessRestart,
        Exception innerException)
        : base("The endpoint operation may have executed, but its outcome could not be confirmed.", innerException)
    {
        OperationId = operationId;
        RequiresProcessRestart = requiresProcessRestart;
    }

    public EndpointOperationId OperationId { get; }
    public bool RequiresProcessRestart { get; }
    public EndpointMutationOutcome MutationOutcome => EndpointMutationOutcome.OutcomeUnknown;
    public bool BlindRetryIsSafe => false;
    public EndpointRpcErrorResponse? Error => InnerException switch
    {
        EndpointRpcRemoteException remoteException => remoteException.Error,
        EndpointRpcTransportException { InnerException: EndpointRpcRemoteException remoteException } =>
            remoteException.Error,
        _ => null
    };
}
