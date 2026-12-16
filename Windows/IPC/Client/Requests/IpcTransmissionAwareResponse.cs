using PasswordManagerLocal.Windows.IPC.Contracts;

namespace PasswordManagerLocal.Windows.IPC.Client.Requests;

public sealed record IpcTransmissionAwareResponse(
    long CorrelationId,
    IpcRequestTransmissionState TransmissionState,
    IpcResponseEnvelope Response);
