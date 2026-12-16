using PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;

namespace PasswordManagerLocal.Common.Tests.TestInfrastructure;

internal sealed class ObservedLifecycleCoordinator(UserLifecycleCoordinatorService inner) : IUserLifecycleCoordinator
{
    private TaskCompletionSource? _next;
    public Task Arm()
    {
        var next = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (Interlocked.CompareExchange(ref _next, next, null) is not null)
            throw new InvalidOperationException("A lifecycle observation is already armed.");
        return next.Task;
    }


    private void Observe() => Interlocked.Exchange(ref _next, null)?.TrySetResult();


    public Task ExecuteAsync(Guid userId, Func<CancellationToken, Task> action, CancellationToken ct = default)
    { Observe(); return inner.ExecuteAsync(userId, action, ct); }


    public Task<T> ExecuteAsync<T>(Guid userId, Func<CancellationToken, Task<T>> action, CancellationToken ct = default)
    { Observe(); return inner.ExecuteAsync(userId, action, ct); }


    public Task<T> ExecuteControlAsync<T>(Guid userId, Func<CancellationToken, Task<T>> action, CancellationToken ct = default)
    { Observe(); return inner.ExecuteControlAsync(userId, action, ct); }


    public bool IsControlOperation(Guid userId) => inner.IsControlOperation(userId);
}
