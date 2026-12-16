using PasswordManagerLocal.Windows.IPC.Server;
using PasswordManagerLocal.Windows.IPC.Transport;

namespace PasswordManagerLocal.Windows.EndpointRpc.Server;

public interface IEndpointRpcServerSessionFactory : IWindowsIpcServerSessionFactory, IAsyncDisposable
{
}
