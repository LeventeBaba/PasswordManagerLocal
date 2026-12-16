namespace PasswordManagerLocal.Windows.IPC.Protocol.Framing;

public sealed record IpcFrameHeader(
    int ProtocolVersion,
    IpcMessageKind MessageKind,
    long CorrelationId,
    int PayloadLength);
