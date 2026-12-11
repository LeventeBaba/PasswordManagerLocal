namespace PasswordManagerLocal.Common.Backend.Sync.Tcp;

public enum SyncProtocolStatusCode
{
    Unknown,
    Unauthenticated,
    Unavailable,
    InvalidMessage,
    PermissionDenied,
    ResourceExhausted,
    FailedPrecondition
}
