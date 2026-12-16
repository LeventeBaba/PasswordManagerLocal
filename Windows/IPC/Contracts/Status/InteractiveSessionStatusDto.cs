namespace PasswordManagerLocal.Windows.IPC.Contracts.Status;

public sealed record InteractiveSessionStatusDto(
    InteractiveSessionStatusState LifecycleState,
    bool AcceptsNewOperations,
    int ActiveOperationCount,
    IpcFailureDto? CleanupFailure,
    DateTimeOffset ChangedAtUtc);
