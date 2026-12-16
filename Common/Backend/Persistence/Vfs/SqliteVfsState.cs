using System.Runtime.InteropServices;

namespace PasswordManagerLocal.Common.Backend.Persistence.Vfs;

internal sealed unsafe class SqliteVfsState(SqliteVfs* parent, SqlitePhysicalLimits limits)
{
    public readonly SqliteVfs* Parent = parent;
    public readonly SqlitePhysicalLimits Limits = limits;
    public readonly object Gate = new();
    public long TemporaryBytes;
    public int TemporaryFiles;
}
