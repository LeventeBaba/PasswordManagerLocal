using System.Runtime.InteropServices;

namespace PasswordManagerLocal.Common.Backend.Persistence.Vfs;

// Sequential layouts mirror sqlite3.h. Pointer fields use native alignment on x86/x64/ARM.
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct SqliteVfsFile
{
    public SqliteIoMethods* Methods;
    public SqliteVfsFile* Inner;
    public long Limit, TemporaryCharge;
    public nint State;
    public int Temporary;
}
