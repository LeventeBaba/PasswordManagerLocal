using PasswordManagerLocal.Windows.IPC.Contracts;
using PasswordManagerLocal.Windows.IPC.Protocol;
using PasswordManagerLocal.Windows.IPC.Serialization;

namespace PasswordManagerLocal.Windows.IPC.Server.Handlers;

public sealed class PingWindowsIpcRequestHandler : IWindowsIpcRequestHandler
{
    public IpcOperationId OperationId => IpcOperationId.Ping;

    public Task<IpcResponseEnvelope> HandleAsync(
        IpcRequestContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();
        context.EnsureNoPayload();
        return Task.FromResult(context.Success(
            new PingResponseDto(DateTimeOffset.UtcNow),
            WindowsIpcJsonContext.Default.PingResponseDto));
    }
}
