namespace PasswordManagerLocal.Common.Core.Models.BackgroundSync;

public sealed record BackgroundSyncChangeResult(
    BackgroundSyncClientState State,
    bool WasOutcomeUncertain);
