using PasswordManagerLocal.Windows.IPC.Lifecycle;

namespace PasswordManagerLocal.Windows.EndpointRpc.Server.Abstractions;

public interface IEndpointRpcSessionReadiness
{
    bool IsReady(IpcConnectionContext connection);
}
