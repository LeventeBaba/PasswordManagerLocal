using PasswordManagerLocal.Common.Core.Responses;



namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Recovery;

public sealed class RunSelfDiagnosticsAndRepairEndpointResponse
{
    public SelfDiagnosticsResultResponse Result { get; set; } = new();
}
