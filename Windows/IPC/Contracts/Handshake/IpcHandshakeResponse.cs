using PasswordManagerLocal.Windows.IPC.Protocol;

namespace PasswordManagerLocal.Windows.IPC.Contracts.Handshake;

public sealed record IpcHandshakeResponse(
    bool Accepted,
    IpcPeerRole ServerRole,
    Guid ConnectionId,
    IpcCapabilities Capabilities,
    IpcError? Error);
