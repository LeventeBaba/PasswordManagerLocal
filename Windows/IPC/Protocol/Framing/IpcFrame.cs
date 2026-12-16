namespace PasswordManagerLocal.Windows.IPC.Protocol.Framing;

public sealed record IpcFrame(
    IpcFrameHeader Header,
    byte[] Payload);
