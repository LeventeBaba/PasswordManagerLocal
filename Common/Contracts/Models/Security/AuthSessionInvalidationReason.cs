namespace PasswordManagerLocal.Common.Contracts.Models.Security;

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
