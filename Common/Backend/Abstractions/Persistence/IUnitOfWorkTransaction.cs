namespace PasswordManagerLocal.Common.Backend.Abstractions.Persistence;

public interface IUnitOfWorkTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken ct = default);


    Task RollbackAsync(CancellationToken ct = default);
}
