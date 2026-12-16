namespace PasswordManagerLocal.Windows.EndpointRpc.Server.Abstractions;

public interface IEndpointRpcRestartRequirementHandler
{
    void RequireProcessRestart(Exception failure);
}
