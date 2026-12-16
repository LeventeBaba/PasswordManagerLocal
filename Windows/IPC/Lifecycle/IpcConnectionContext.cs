using PasswordManagerLocal.Windows.IPC.Protocol;

namespace PasswordManagerLocal.Windows.IPC.Lifecycle;

public sealed record IpcConnectionContext(
    Guid ConnectionId,
    IpcPeerRole PeerRole,
    int PeerProcessId,
    int PeerWindowsSessionId,
    Guid PeerSessionId,
    IpcCapabilities PeerCapabilities);
