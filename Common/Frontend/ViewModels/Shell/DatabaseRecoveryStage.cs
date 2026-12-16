namespace PasswordManagerLocal.Common.Frontend.ViewModels.Shell;

internal enum DatabaseRecoveryStage
{
    None,
    RecoveryRequired,
    FinalConfirmation,
    Declined,
    ResetFailed
}
