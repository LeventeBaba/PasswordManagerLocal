using PasswordManagerLocal.Windows.IPC.Lifecycle;

namespace PasswordManagerLocal.Windows.EndpointRpc.Server;

public interface IEndpointRpcSessionReadiness
{
    bool IsReady(IpcConnectionContext connection);
}
