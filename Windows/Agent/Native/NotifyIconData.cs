using System.Runtime.InteropServices;

namespace PasswordManagerLocal.Windows.Agent.Native;

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal struct NotifyIconData
{
    internal uint Size;
    internal nint Window;
    internal uint Id;
    internal uint Flags;
    internal uint CallbackMessage;
    internal nint Icon;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string Tip;
    internal uint State;
    internal uint StateMask;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] internal string Info;
    internal uint TimeoutOrVersion;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] internal string InfoTitle;
    internal uint InfoFlags;
    internal Guid GuidItem;
    internal nint BalloonIcon;
}
