using System.ComponentModel;
using System.Runtime.InteropServices;

namespace PasswordManagerLocal.Windows.Ipc.Coordination.UserContext;

/// <summary>Distinguishes the Store build and its stable package family from an unpackaged installation.</summary>
public static class WindowsPackageContext
{
#if PML_WINDOWS_STORE
    public static bool IsStoreBuild => true;
#else
    public static bool IsStoreBuild => false;
#endif

    private static readonly Lazy<string?> FamilyName = new(ReadPackageFamilyName);

    public static string? PackageFamilyName => FamilyName.Value;

    public static string GetApplicationIdentifier(string applicationIdentifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationIdentifier);
        if (!IsStoreBuild)
            return applicationIdentifier;

        EnsurePackageIdentity();
        return applicationIdentifier + ":MSIX:" + PackageFamilyName;
    }


    public static void EnsurePackageIdentity()
    {
        if (IsStoreBuild && PackageFamilyName is null)
            throw new InvalidOperationException(
                "Install the Microsoft Store MSIX before running this build. Its executable is not a portable release.");
    }


    private static unsafe string? ReadPackageFamilyName()
    {
        if (!OperatingSystem.IsWindows())
            return null;

        uint length = 0;
        var result = GetCurrentPackageFamilyName(ref length, null);
        if (result == 15700) // APPMODEL_ERROR_NO_PACKAGE
            return null;
        if (result != 122 || length is < 2 or > 1024) // ERROR_INSUFFICIENT_BUFFER
            throw new Win32Exception(result);

        var buffer = new char[length];
        fixed (char* value = buffer)
        {
            result = GetCurrentPackageFamilyName(ref length, value);
            if (result != 0)
                throw new Win32Exception(result);
            return new string(value, 0, checked((int)length - 1));
        }
    }


    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern unsafe int GetCurrentPackageFamilyName(ref uint packageFamilyNameLength, char* packageFamilyName);
}
