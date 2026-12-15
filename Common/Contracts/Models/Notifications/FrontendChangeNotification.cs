namespace PasswordManagerLocal.Common.Contracts.Models.Notifications;

public sealed record FrontendChangeNotification(
    Guid RuntimeInstanceId,
    long Sequence,
    FrontendChangeScope Scope,
    Guid? UserId,
    DateTimeOffset OccurredAtUtc);
