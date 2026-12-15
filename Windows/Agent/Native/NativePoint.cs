using System.Runtime.InteropServices;

namespace PasswordManagerLocal.Windows.Agent.Native;

[StructLayout(LayoutKind.Sequential)]
internal struct NativePoint
{
    internal int X;
    internal int Y;
}
