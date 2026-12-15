using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Models.Runtime;
using PasswordManagerLocal.Common.Contracts.Models.Runtime;
using PasswordManagerLocal.Common.Contracts.Models.BackgroundSync;

namespace PasswordManagerLocal.Windows.Agent.Backend;

public sealed record WindowsAgentBackendOwnerSnapshot(
    WindowsAgentBackendOwnerState State,
    BackendRuntimeSnapshot Runtime,
    InteractiveSessionLifecycleSnapshot InteractiveSession,
    SyncRuntimeSnapshot Synchronization,
    BackendLifetimeReason ActiveReasons,
    bool RequiresProcessRestart,
    bool IsResetting,
    Exception? Failure,
    DateTimeOffset ChangedAtUtc);
