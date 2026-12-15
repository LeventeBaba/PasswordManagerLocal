namespace PasswordManagerLocal.Common.Core.Exceptions.Devices;

public sealed class DeviceIdentityNotInitilaizedException : InvalidOperationException
{
    public DeviceIdentityNotInitilaizedException()
        : base("Device identity is not initialized.")
    {
    }
}
