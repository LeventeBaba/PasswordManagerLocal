namespace PasswordManagerLocal.Common.Contracts.Models.Runtime;

public enum BackendRuntimeFailureKind
{
    None,
    DatabaseCompatibility,
    PlatformKeyUnavailable,
    StorageUnavailable,
    StartupFailure,
    InteractiveCleanupFailure,
    ShutdownFailure,
    DatabaseConfigurationInvalid,
    DatabaseKeyUnavailable,
    DatabaseUnreadable,
    DatabaseResetIncomplete
}
