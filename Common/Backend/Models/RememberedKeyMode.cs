namespace PasswordManagerLocal.Common.Backend.Models;

public enum RememberedKeyMode : byte
{
    Compatibility,
    Biometric,
    DeviceCredential,
    Unavailable
}
