using System.Runtime.InteropServices;

namespace PasswordManagerLocal.Common.Backend.Persistence.Vfs;

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct SqliteVfs
{
    public int Version, FileBytes, MaximumPath;
    public SqliteVfs* Next;
    public byte* Name;
    public nint AppData;
    public delegate* unmanaged[Cdecl]<SqliteVfs*, byte*, SqliteVfsFile*, int, int*, int> Open;
    public delegate* unmanaged[Cdecl]<SqliteVfs*, byte*, int, int> Delete;
    public delegate* unmanaged[Cdecl]<SqliteVfs*, byte*, int, int*, int> Access;
    public delegate* unmanaged[Cdecl]<SqliteVfs*, byte*, int, byte*, int> FullPath;
    public delegate* unmanaged[Cdecl]<SqliteVfs*, byte*, void*> DlOpen;
    public delegate* unmanaged[Cdecl]<SqliteVfs*, int, byte*, void> DlError;
    public delegate* unmanaged[Cdecl]<SqliteVfs*, void*, byte*, void*> DlSym;
    public delegate* unmanaged[Cdecl]<SqliteVfs*, void*, void> DlClose;
    public delegate* unmanaged[Cdecl]<SqliteVfs*, int, byte*, int> Randomness;
    public delegate* unmanaged[Cdecl]<SqliteVfs*, int, int> Sleep;
    public delegate* unmanaged[Cdecl]<SqliteVfs*, double*, int> CurrentTime;
    public delegate* unmanaged[Cdecl]<SqliteVfs*, int, byte*, int> LastError;
    public delegate* unmanaged[Cdecl]<SqliteVfs*, long*, int> CurrentTime64;
    public delegate* unmanaged[Cdecl]<SqliteVfs*, byte*, void*, int> SetSystemCall;
    public delegate* unmanaged[Cdecl]<SqliteVfs*, byte*, void*> GetSystemCall;
    public delegate* unmanaged[Cdecl]<SqliteVfs*, byte*, byte*> NextSystemCall;
}
