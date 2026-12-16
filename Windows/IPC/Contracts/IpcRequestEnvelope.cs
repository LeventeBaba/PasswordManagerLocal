using PasswordManagerLocal.Windows.IPC.Protocol;

namespace PasswordManagerLocal.Windows.IPC.Contracts;

public sealed record IpcRequestEnvelope(
    IpcOperationId OperationId,
    byte[]? Payload);
