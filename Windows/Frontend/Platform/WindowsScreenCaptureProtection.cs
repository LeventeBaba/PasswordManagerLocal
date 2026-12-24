using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace PasswordManagerLocal.Windows.Frontend.Platform;

internal static partial class WindowsScreenCaptureProtection
{
    private const uint ExcludeFromCapture = 0x00000011;

    public static bool TryApply(Window window)
    {
        // Older versions interpret this value as WDA_MONITOR, with different
        // display behavior. Only request the exclusion policy on supported builds.
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041) ||
            window.TryGetPlatformHandle() is not { HandleDescriptor: "HWND" } handle ||
            handle.Handle == IntPtr.Zero)
        {
            return false;
        }

        if (SetWindowDisplayAffinity(handle.Handle, ExcludeFromCapture))
            return true;

        WindowsFrontendDebugLog.Error($"Setting window capture protection failed (Win32 error {Marshal.GetLastPInvokeError()}).");
        return false;
    }


    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowDisplayAffinity(IntPtr window, uint affinity);
}
