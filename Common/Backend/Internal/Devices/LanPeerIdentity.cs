using PasswordManagerLocal.Common.Backend.Models;

namespace PasswordManagerLocal.Common.Backend.Internal.Devices;

internal static class LanPeerIdentity
{
    internal static bool IsTrustedPeerCandidate(Device? device) =>
        device is not null &&
        device.Id != Guid.Empty &&
        device.IsTrusted &&
        !device.IsBlocked &&
        device.PublicKey.Length != 0 &&
        device.SignPublicKey.Length != 0 &&
        !string.IsNullOrWhiteSpace(device.TlsCertFingerprint);
}
