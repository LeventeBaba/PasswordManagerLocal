namespace PasswordManagerLocal.Windows.IPC.Contracts.Status;

public sealed record SynchronizationStatusDto(
    SynchronizationStatusState State,
    IpcFailureDto? LastFailure);
