namespace PasswordManagerLocal.Common.Contracts.Devices;

public enum DeviceSyncCompatibility
{
    None,
    RemoteUpdateRequired,
    LocalUpdateRequired,
    VersionsDiffer
}
