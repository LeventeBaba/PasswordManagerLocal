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
}
