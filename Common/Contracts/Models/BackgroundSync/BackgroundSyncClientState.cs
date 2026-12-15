namespace PasswordManagerLocal.Common.Contracts.Models.BackgroundSync;

public sealed record BackgroundSyncClientState(
    bool IsEnabled,
    bool IsAvailable,
    bool IsDegraded,
    bool IsTransitionInProgress,
    BackgroundSyncClientFailureKind FailureKind,
    string? SafeMessage,
    BackgroundSyncOperationalState OperationalState = BackgroundSyncOperationalState.Unspecified);
