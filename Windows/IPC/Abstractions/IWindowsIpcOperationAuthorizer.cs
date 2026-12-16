using PasswordManagerLocal.Windows.IPC.Server;

namespace PasswordManagerLocal.Windows.IPC.Abstractions;

public interface IWindowsIpcOperationAuthorizer
{
    IpcAuthorizationDecision Authorize(IpcRequestContext context);
}
