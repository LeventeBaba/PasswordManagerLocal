using PasswordManagerLocal.Windows.IPC.Protocol;

namespace PasswordManagerLocal.Windows.IPC.Abstractions.Transport;

public interface IWindowsIpcConnection : IAsyncDisposable
{
    Guid ConnectionId { get; }
    int? VerifiedPeerProcessId { get; }
    bool IsConnected { get; }

    ValueTask<IpcFrame?> ReadFrameAsync(CancellationToken cancellationToken = default);


    ValueTask WriteFrameAsync(IpcFrame frame, CancellationToken cancellationToken = default);


    ValueTask<IpcFrameWriteResult> TryWriteFrameAsync(
        IpcFrame frame,
        Func<bool> tryBeginWrite,
        CancellationToken queuedCancellationToken,
        CancellationToken shutdownCancellationToken);
}
