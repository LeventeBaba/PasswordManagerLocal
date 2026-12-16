using System.Runtime.InteropServices;

namespace PasswordManagerLocal.Common.Backend.Persistence.Vfs;

internal static unsafe class SqliteVfsNativeMethods
{
    // The same sqlite3mc binary used by SQLite3MC.PCLRaw.provider; never load system SQLite.
    [DllImport("sqlite3mc", EntryPoint = "sqlite3_vfs_find", CallingConvention = CallingConvention.Cdecl)]
    internal static extern SqliteVfs* Find(byte* name);


    [DllImport("sqlite3mc", EntryPoint = "sqlite3_vfs_register", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int Register(SqliteVfs* vfs, int makeDefault);


    [DllImport("sqlite3mc", EntryPoint = "sqlite3_vfs_unregister", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int Unregister(SqliteVfs* vfs);


    [DllImport("sqlite3mc", EntryPoint = "sqlite3mc_vfs_create", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int CreateCipherVfs(byte* baseName, int makeDefault);
}
