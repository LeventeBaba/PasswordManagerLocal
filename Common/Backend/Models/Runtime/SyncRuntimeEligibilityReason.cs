namespace PasswordManagerLocal.Common.Backend.Models.Runtime;

public enum SyncRuntimeEligibilityReason
{
    Eligible,
    NoLocalProfiles,
    LocalSynchronizationDisabled,
    NoRemoteDevices,
    NoEligibleRemoteDevices,
    EvaluationFailed
}
