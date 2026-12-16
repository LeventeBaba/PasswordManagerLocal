using PasswordManagerLocal.Windows.EndpointRpc.Contracts;

namespace PasswordManagerLocal.Windows.EndpointRpc.Client.Exceptions;

public sealed class EndpointOperationPartiallyCommittedException : Exception, PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IPartiallyCommittedOperation
{
    public EndpointOperationPartiallyCommittedException(
        EndpointOperationId operationId,
        bool requiresProcessRestart,
        Exception innerException)
        : base("The endpoint operation committed authoritative state, but required follow-up work did not complete.", innerException)
    {
        OperationId = operationId;
        RequiresProcessRestart = requiresProcessRestart;
    }

    public EndpointOperationId OperationId { get; }
    public bool RequiresRecovery => true;
    public bool RequiresProcessRestart { get; }
    public EndpointMutationOutcome MutationOutcome => EndpointMutationOutcome.PartiallyCommittedRecoveryRequired;
    public bool BlindRetryIsSafe => false;
}
