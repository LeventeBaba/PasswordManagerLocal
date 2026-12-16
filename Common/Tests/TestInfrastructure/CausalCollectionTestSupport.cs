using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Services;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Devices;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Vault;
using PasswordManagerLocal.Common.Backend.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;

namespace PasswordManagerLocal.Common.Tests.TestInfrastructure;

internal static class CausalCollectionTestSupport
{
    internal static IUserSnapshotPublisherService CreateRealPublisher(IServiceProvider services) =>
        new UserSnapshotPublisherService(
            services.GetRequiredService<IUserSyncSnapshotRepository>(),
            services.GetRequiredService<IUserSyncStateRepository>(),
            services.GetRequiredService<IUserRevisionKnowledgeRepository>(),
            services.GetRequiredService<IDeviceIdentityService>(),
            services.GetRequiredService<IUnitOfWork>(),
            services.GetRequiredService<IUserLifecycleCoordinator>(),
            services.GetRequiredService<IDeletedUserBarrierRepository>());

    internal static IUserTombstoneGarbageCollector CreateCollector(
        IServiceProvider services,
        IUserSnapshotPublisherService publisher) =>
        new UserTombstoneGarbageCollectionService(
            services.GetRequiredService<IUserRepository>(),
            services.GetRequiredService<IDeletedUserBarrierRepository>(),
            services.GetRequiredService<IUserMembershipAuthorizationRepository>(),
            services.GetRequiredService<IUserOriginRemovalCutoffRepository>(),
            services.GetRequiredService<IUserRevisionKnowledgeRepository>(),
            services.GetRequiredService<IUserSyncSnapshotRepository>(),
            services.GetRequiredService<IUserMembershipAuthorizationService>(),
            services,
            services.GetRequiredService<IUserDataReaderService>(),
            services.GetRequiredService<IUserDataWriterService>(),
            publisher,
            services.GetRequiredService<ISyncQueueWriterService>(),
            services.GetRequiredService<IPendingSyncActivationService>(),
            services.GetRequiredService<IUserLifecycleCoordinator>(),
            services.GetRequiredService<IInteractiveSessionStateService>(),
            services.GetRequiredService<IUnitOfWork>());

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
}
