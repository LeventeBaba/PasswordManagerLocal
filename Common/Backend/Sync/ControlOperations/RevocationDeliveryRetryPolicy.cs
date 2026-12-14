using PasswordManagerLocal.Common.Backend.Constants;

namespace PasswordManagerLocal.Common.Backend.Sync.ControlOperations;

internal static class RevocationDeliveryRetryPolicy
{
    internal static TimeSpan RetryDelay(int attempt) =>
        TimeSpan.FromSeconds(Math.Min(
            RevocationDeliveryConstants.MaximumRetryDelaySeconds,
            1 << Math.Clamp(attempt - 1, 0, RevocationDeliveryConstants.MaximumRetryExponent)));
}
