using System.Runtime.InteropServices;

namespace PasswordManagerLocal.Windows.Agent.Native;

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal struct WindowClassEx
{
    internal uint Size;
    internal uint Style;
    internal nint WindowProcedure;
    internal int ClassExtraBytes;
    internal int WindowExtraBytes;
    internal nint Instance;
    internal nint Icon;
    internal nint Cursor;
    internal nint BackgroundBrush;
    [MarshalAs(UnmanagedType.LPWStr)] internal string? MenuName;
    [MarshalAs(UnmanagedType.LPWStr)] internal string ClassName;
    internal nint SmallIcon;
}
