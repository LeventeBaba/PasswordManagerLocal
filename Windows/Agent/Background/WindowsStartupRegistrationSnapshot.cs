namespace PasswordManagerLocal.Windows.Agent.Background;

public sealed record WindowsStartupRegistrationSnapshot(
    bool EntryExists,
    bool IsRegistered,
    string? Command)
{
    public bool IsPackageManaged { get; init; }
    public WindowsStartupTaskState? TaskState { get; init; }
    public bool HasRegistrationMismatch => !IsPackageManaged && EntryExists != IsRegistered;
    public bool HasActiveRegistration => IsPackageManaged ? IsRegistered : EntryExists;
}
