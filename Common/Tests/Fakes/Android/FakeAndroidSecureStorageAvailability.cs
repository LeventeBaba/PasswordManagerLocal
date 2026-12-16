using PasswordManagerLocal.Android.Runtime.Abstractions;

namespace PasswordManagerLocal.Common.Tests.Fakes.Android;

public sealed class FakeAndroidSecureStorageAvailability : IAndroidSecureStorageAvailability
{
    public bool IsAvailable { get; set; } = true;
}
