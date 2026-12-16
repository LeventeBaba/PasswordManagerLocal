using PasswordManagerLocal.Windows.IPC.Lifecycle;

namespace PasswordManagerLocal.Windows.IPC.Abstractions.Server;

public interface IWindowsIpcHandshakeAuthorizer
{
    IpcHandshakeAuthorizationDecision Authorize(IpcConnectionContext connection);
}
