namespace PasswordManagerLocal.Common.Contracts.Models.Devices;

public enum DeviceSyncCompatibility
{
    None,
    RemoteUpdateRequired,
    LocalUpdateRequired,
    VersionsDiffer
}
