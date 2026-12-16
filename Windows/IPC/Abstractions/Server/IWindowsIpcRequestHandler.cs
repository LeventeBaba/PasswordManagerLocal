using PasswordManagerLocal.Windows.IPC.Contracts;
using PasswordManagerLocal.Windows.IPC.Protocol;

namespace PasswordManagerLocal.Windows.IPC.Abstractions.Server;

public interface IWindowsIpcRequestHandler
{
    IpcOperationId OperationId { get; }

    Task<IpcResponseEnvelope> HandleAsync(
        IpcRequestContext context,
        CancellationToken cancellationToken);
}
