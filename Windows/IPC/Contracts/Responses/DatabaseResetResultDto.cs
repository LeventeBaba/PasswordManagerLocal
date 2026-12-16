namespace PasswordManagerLocal.Windows.IPC.Contracts.Responses;

public sealed record DatabaseResetResultDto(
    bool Completed,
    bool RequiresProcessRestart,
    string? SafeMessage);
