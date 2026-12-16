namespace PasswordManagerLocal.Common.Backend.Models.Runtime;

public sealed record BackendExecutionProfile(
    TimeSpan LocalDiscoveryInterval,
    TimeSpan NetworkConfigurationPollInterval,
    TimeSpan DeviceOnlineTimeout);
