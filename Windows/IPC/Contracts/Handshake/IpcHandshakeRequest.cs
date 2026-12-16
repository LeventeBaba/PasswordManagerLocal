using PasswordManagerLocal.Windows.IPC.Protocol;

namespace PasswordManagerLocal.Windows.IPC.Contracts.Handshake;

public sealed record IpcHandshakeRequest(
    IpcPeerRole ClientRole,
    int ProcessId,
    int WindowsSessionId,
    Guid SessionId,
    IpcCapabilities Capabilities);
