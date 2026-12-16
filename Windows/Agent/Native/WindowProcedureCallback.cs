using System.Runtime.InteropServices;

namespace PasswordManagerLocal.Windows.Agent.Native;

[UnmanagedFunctionPointer(CallingConvention.Winapi)]
internal delegate nint WindowProcedureCallback(nint window, uint message, nuint wParam, nint lParam);
