namespace PasswordManagerLocal.Windows.IPC.Lifecycle;

public sealed record IpcConnectionLifecycleNotification(
    Guid ConnectionId,
    IpcConnectionLifecycleState State,
    IpcConnectionContext? Context,
    IpcDisconnectKind DisconnectKind,
    DateTimeOffset OccurredAtUtc);
