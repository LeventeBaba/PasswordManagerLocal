using System.Runtime.InteropServices;

namespace PasswordManagerLocal.Windows.Agent.Native;

[StructLayout(LayoutKind.Sequential)]
internal struct CreateStruct
{
    internal nint CreateParameters;
    internal nint Instance;
    internal nint Menu;
    internal nint Parent;
    internal int Height;
    internal int Width;
    internal int Y;
    internal int X;
    internal int Style;
    internal nint Name;
    internal nint Class;
    internal uint ExtendedStyle;
}
