namespace PasswordManagerLocal.Common.Core.Models.Security;

public enum AuthSessionInvalidationReason
{
    None,
    LoggedOut,
    Expired,
    ProfilePasswordChanged,
    CanonicalRecovered,
    ProfileRemoved,
    LocalDataVerificationFailed
}
