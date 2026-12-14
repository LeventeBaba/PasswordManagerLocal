namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;

public interface IUserSyncCatchUpService
{
    Task EnqueueAsync(Guid userId, Guid targetDeviceId, CancellationToken ct = default);
}
