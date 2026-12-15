namespace PasswordManagerLocal.Common.Contracts.Models.BackgroundSync;

public sealed record BackgroundSyncChangeResult(
    BackgroundSyncClientState State,
    bool WasOutcomeUncertain);
