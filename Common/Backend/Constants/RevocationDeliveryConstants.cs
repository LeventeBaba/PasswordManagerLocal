namespace PasswordManagerLocal.Common.Backend.Constants;

internal static class RevocationDeliveryConstants
{
    internal static readonly TimeSpan HealthCheckInterval = TimeSpan.FromSeconds(30);
    internal static readonly TimeSpan ChangeDebounce = TimeSpan.FromMilliseconds(75);
    internal const int MaximumRetryDelaySeconds = 60;
    internal const int MaximumRetryExponent = 6;
}
