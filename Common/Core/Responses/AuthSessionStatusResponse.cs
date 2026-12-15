using PasswordManagerLocal.Common.Core.Models.Security;


namespace PasswordManagerLocal.Common.Core.Responses;

public sealed class AuthSessionStatusResponse
{
    public bool IsAuthenticated { get; set; }
    public AuthSessionInvalidationReason InvalidationReason { get; set; } = AuthSessionInvalidationReason.None;
    public DateTimeOffset? ExpiresAtUtc { get; set; }
}
