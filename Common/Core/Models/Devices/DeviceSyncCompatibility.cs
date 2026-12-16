namespace PasswordManagerLocal.Common.Core.Models.Devices;

public enum DeviceSyncCompatibility
{
    None,
    RemoteUpdateRequired,
    LocalUpdateRequired,
    VersionsDiffer
}
