using System.Runtime.InteropServices;

namespace PasswordManagerLocal.Common.Backend.Persistence.Vfs;

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct SqliteIoMethods
{
    public int Version;
    public delegate* unmanaged[Cdecl]<SqliteVfsFile*, int> Close;
    public delegate* unmanaged[Cdecl]<SqliteVfsFile*, void*, int, long, int> Read, Write;
    public delegate* unmanaged[Cdecl]<SqliteVfsFile*, long, int> Truncate;
    public delegate* unmanaged[Cdecl]<SqliteVfsFile*, int, int> Sync;
    public delegate* unmanaged[Cdecl]<SqliteVfsFile*, long*, int> FileSize;
    public delegate* unmanaged[Cdecl]<SqliteVfsFile*, int, int> Lock, Unlock;
    public delegate* unmanaged[Cdecl]<SqliteVfsFile*, int*, int> CheckLock;
    public delegate* unmanaged[Cdecl]<SqliteVfsFile*, int, void*, int> FileControl;
    public delegate* unmanaged[Cdecl]<SqliteVfsFile*, int> SectorSize, Characteristics;
    public delegate* unmanaged[Cdecl]<SqliteVfsFile*, int, int, int, void**, int> ShmMap;
    public delegate* unmanaged[Cdecl]<SqliteVfsFile*, int, int, int, int> ShmLock;
    public delegate* unmanaged[Cdecl]<SqliteVfsFile*, void> ShmBarrier;
    public delegate* unmanaged[Cdecl]<SqliteVfsFile*, int, int> ShmUnmap;
    public delegate* unmanaged[Cdecl]<SqliteVfsFile*, long, int, void**, int> Fetch;
    public delegate* unmanaged[Cdecl]<SqliteVfsFile*, long, void*, int> Unfetch;
}
