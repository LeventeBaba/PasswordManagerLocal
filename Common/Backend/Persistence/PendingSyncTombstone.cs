using PasswordManagerLocal.Common.Backend.Models;

namespace PasswordManagerLocal.Common.Backend.Persistence;

internal sealed class PendingSyncTombstone
{
    public SyncTombstone? Value { get; set; }
    public bool IsNew { get; set; }
}
