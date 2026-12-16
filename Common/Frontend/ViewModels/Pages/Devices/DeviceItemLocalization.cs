namespace PasswordManagerLocal.Common.Frontend.ViewModels.Pages.Devices;

public sealed class DeviceItemLocalization
{
    public required string CurrentDeviceLabel { get; init; }
    public required string BlockedLabel { get; init; }
    public required string TrustedLabel { get; init; }
    public required string NotTrustedLabel { get; init; }
    public required string SyncEnabledLabel { get; init; }
    public required string SyncDisabledLabel { get; init; }
    public string RemoteUpdateRequiredLabel { get; init; } = string.Empty;
    public string LocalUpdateRequiredLabel { get; init; } = string.Empty;
    public string SyncVersionsDifferLabel { get; init; } = string.Empty;
    public string SyncResumesAfterUpdateLabel { get; init; } = string.Empty;
    public required string OnlineLabel { get; init; }
    public required string OfflineLabel { get; init; }
    public required string SyncToggleOnLabel { get; init; }
    public required string SyncToggleOffLabel { get; init; }
    public required string WindowsPcLabel { get; init; }
    public required string AndroidMobileLabel { get; init; }
    public required string UnknownDeviceTypeLabel { get; init; }
    public required string SaveNameLabel { get; init; }
    public required string UnblockLabel { get; init; }
    public required string DisconnectLabel { get; init; }
    public required string DeviceNameLabel { get; init; }
    public required string DeviceLastLoginDateLabel { get; init; }
    public required string DevicePreviousLoginDateLabel { get; init; }
    public required string DeviceLastSyncLabel { get; init; }
    public required string CurrentDeviceLinkedAtLabel { get; init; }
    public required string RemoteDeviceLinkedAtLabel { get; init; }
    public required string DeviceBlockedReasonLabel { get; init; }
    public required string DeviceBlockedAtLabel { get; init; }
    public required string DeviceInvalidAttemptsLabel { get; init; }
}
