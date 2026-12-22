using PasswordManagerLocal.Common.Backend.Internal.Enrollment;
using PasswordManagerLocal.Common.Backend.Notifications;
using PasswordManagerLocal.Common.Core.Abstractions.Preferences;
using PasswordManagerLocal.Common.Core.Preferences;
using Microsoft.Extensions.DependencyInjection;
using PasswordManagerLocal.Common.Core.Abstractions.Endpoints;
using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using PasswordManagerLocal.Common.Backend.Abstractions.Notifications;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Security;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Abstractions.Sync.Discovery;
using PasswordManagerLocal.Common.Backend.Abstractions.Sync.Presence;
using PasswordManagerLocal.Common.Backend.Configuration;
using PasswordManagerLocal.Common.Backend.Internal.Devices;
using PasswordManagerLocal.Common.Backend.Persistence;
using PasswordManagerLocal.Common.Backend.Repositories;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Services;
using PasswordManagerLocal.Common.Backend.Services.Hosted;
using PasswordManagerLocal.Common.Backend.Sync.Discovery;
using PasswordManagerLocal.Common.Backend.Sync.Presence;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Sync.Tcp;
using PasswordManagerLocal.Common.Backend.Utils;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Devices;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Enrollment;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Recovery;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Vault;
using PasswordManagerLocal.Common.Backend.Internal.Revocation;
using PasswordManagerLocal.Common.Backend.Persistence.AccountStorage;
using PasswordManagerLocal.Common.Backend.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Services.Devices;
using PasswordManagerLocal.Common.Backend.Services.Enrollment;
using PasswordManagerLocal.Common.Backend.Services.Recovery;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Services.Vault;

namespace PasswordManagerLocal.Common.Backend;

public static class BackendServiceCollectionExtensions
{
    public static IServiceCollection AddPasswordManagerLocalBackend(
        this IServiceCollection services,
        BackendStoragePaths storagePaths,
        IKeyProtector keyProtector,
        ILocalDiscoveryNetworkLease discoveryNetworkLease,
        IBackendExecutionProfileProvider executionProfileProvider)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddPasswordManagerLocalBackendCore(
            storagePaths,
            keyProtector,
            discoveryNetworkLease,
            executionProfileProvider);
        services.AddPasswordManagerLocalSynchronization();
        services.AddPasswordManagerLocalInteractiveServices();
        return services;
    }


    public static IServiceCollection AddPasswordManagerLocalBackendCore(
        this IServiceCollection services,
        BackendStoragePaths storagePaths,
        IKeyProtector keyProtector,
        ILocalDiscoveryNetworkLease discoveryNetworkLease,
        IBackendExecutionProfileProvider executionProfileProvider)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(storagePaths);
        ArgumentNullException.ThrowIfNull(keyProtector);
        ArgumentNullException.ThrowIfNull(discoveryNetworkLease);
        ArgumentNullException.ThrowIfNull(executionProfileProvider);

        services.AddSingleton<ISingleUserModePreferenceStore>(
            _ => new FileSingleUserModePreferenceStore(storagePaths.RootDirectory));
        services.AddSingleton(storagePaths);
        services.AddSingleton<IBackendExecutionProfileProvider>(executionProfileProvider);
        services.AddSingleton<BackendChangeEventHub>();
        services.AddSingleton<IBackendChangePublisher>(sp => sp.GetRequiredService<BackendChangeEventHub>());
        services.AddSingleton<IBackendChangeSource>(sp => sp.GetRequiredService<BackendChangeEventHub>());
        services.AddSingleton<IDeviceEnrollmentAvailability>(executionProfileProvider);
        services.AddSingleton<IKeyProtector>(keyProtector);
        services.AddSingleton<ILocalDiscoveryNetworkLease>(discoveryNetworkLease);
        services.AddSingleton<SqliteConnectionFactory>();
        services.AddSingleton<ICriticalControlIngressStore, CriticalControlIngressStore>();
        services.AddSingleton<IBackendInitializationService, BackendInitializationService>();
        services.AddScoped<SqliteSession>();
        services.AddSingleton<SynchronizationEvidenceMaintenanceState>();
        services.AddScoped<SqliteStorageRetentionAnalyzer>();
        services.AddScoped<SqliteSynchronizationEvidenceCompactor>();
        services.AddScoped<IUserCanonicalRecoveryStore, UserCanonicalRecoveryStore>();
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<SqliteSession>());
        services.AddScoped<IUserAccountDeletionStore, UserAccountDeletionStore>();
        services.AddScoped<IUserRecoveryJournalStore, UserRecoveryJournalStore>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IDeviceRepository, DeviceRepository>();
        services.AddScoped<IUserDeviceRepository, UserDeviceRepository>();
        services.AddScoped<ILocalUserDeviceRepository, LocalUserDeviceRepository>();
        services.AddScoped<ISyncRouteRepository, SyncRouteRepository>();
        services.AddScoped<ISyncRuntimeEligibilityService, SyncRuntimeEligibilityRepository>();
        services.AddScoped<ISyncQueueRepository, SyncQueueRepository>();
        services.AddScoped<ISyncItemRepository, SyncItemRepository>();
        services.AddScoped<ISyncTombstoneRepository, SyncTombstoneRepository>();
        services.AddScoped<IDeviceIdentityRepository, DeviceIdentityRepository>();
        services.AddScoped<IUserSyncSnapshotRepository, UserSyncSnapshotRepository>();
        services.AddScoped<IUserSyncStateRepository, UserSyncStateRepository>();
        services.AddScoped<IUserRevisionKnowledgeRepository, UserRevisionKnowledgeRepository>();
        services.AddScoped<IRevocationReceiptRepository, RevocationReceiptRepository>();
        services.AddScoped<IRevocationReceiptService, RevocationReceiptService>();
        services.AddScoped<IRevocationDeliveryService, RevocationDeliveryService>();
        services.AddSingleton<IRevocationDeliveryActivity, RevocationDeliveryActivity>();
        services.AddSingleton<RevocationDeliveryRuntimeHostedService>();
        services.AddScoped<IUserControlOperationRepository, UserControlOperationRepository>();
        services.AddScoped<IUserControlStateRepository, UserControlStateRepository>();
        services.AddScoped<IUserMembershipAuthorizationRepository, UserMembershipAuthorizationRepository>();
        services.AddScoped<IUserOriginRemovalCutoffRepository, UserOriginRemovalCutoffRepository>();
        services.AddScoped<IDeviceEnrollmentCommitRepository, DeviceEnrollmentCommitRepository>();
        services.AddScoped<IDeletedUserBarrierRepository, DeletedUserBarrierRepository>();
        services.AddScoped<IUserCanonicalCheckpointRepository, UserCanonicalCheckpointRepository>();
        services.AddScoped<IUserSyncFaultRepository, UserSyncFaultRepository>();

        services.AddScoped<IUserDataBundleIntegrityService, UserDataBundleIntegrityService>();
        services.AddScoped<IUserDataBundleVerificationService, UserDataBundleVerificationService>();
        services.AddScoped<IUserSnapshotBatchVerificationService, UserSnapshotBatchVerificationService>();
        services.AddScoped<IUserSyncFaultService, UserSyncFaultService>();
        services.AddScoped<IUserCanonicalHealthService, UserCanonicalHealthService>();
        services.AddScoped<IDatabaseHealthService, DatabaseHealthService>();

        services.AddSingleton<IUserLifecycleCoordinator, UserLifecycleCoordinatorService>();
        services.AddSingleton<InteractiveSessionStateService>();
        services.AddSingleton<IInteractiveSessionStateService>(sp => sp.GetRequiredService<InteractiveSessionStateService>());
        services.AddSingleton<IInteractiveSessionLifetime>(sp => sp.GetRequiredService<InteractiveSessionStateService>());
        services.AddSingleton<IInteractiveUserDataStateAccessor, InteractiveUserDataStateService>();
        services.AddSingleton(TimeProvider.System);

        services.AddSingleton<UserPostLoginWorkSchedulerService>();
        services.AddSingleton<IUserPostLoginWorkScheduler>(sp => sp.GetRequiredService<UserPostLoginWorkSchedulerService>());
        services.AddSingleton<UserPostLoginWorkHostedService>();
        services.AddSingleton<IBackendHostedService>(sp => sp.GetRequiredService<UserPostLoginWorkHostedService>());
        services.AddScoped<IUserLoginPreparationService, UserLoginPreparationService>();

        services.AddSingleton<UserDataRecoverySchedulerService>();
        services.AddSingleton<IUserDataRecoveryScheduler>(sp => sp.GetRequiredService<UserDataRecoverySchedulerService>());
        services.AddSingleton<UserDataRecoveryHostedService>();
        services.AddSingleton<IBackendHostedService>(sp => sp.GetRequiredService<UserDataRecoveryHostedService>());
        services.AddSingleton<LocalDeviceCleanupHostedService>();
        services.AddSingleton<IBackendHostedService>(sp => sp.GetRequiredService<LocalDeviceCleanupHostedService>());
        services.AddSingleton<PendingUserControlOperationRecoveryHostedService>();
        services.AddSingleton<IBackendHostedService>(sp => sp.GetRequiredService<PendingUserControlOperationRecoveryHostedService>());

        return services;
    }


    public static IServiceCollection AddPasswordManagerLocalSynchronization(
        this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<ISyncVersionClockStore, SyncVersionClockStore>();
        services.AddSingleton<ISyncVersionClockService, SyncVersionClockService>();
        services.AddSingleton<IDeviceIdentityService, DeviceIdentityService>();
        services.AddSingleton<ISyncDeviceIdentityService, SyncDeviceIdentityService>();
        services.AddSingleton<IDiscoveredDeviceEndpointRegistry, DiscoveredDeviceEndpointRegistry>();
        services.AddSingleton<IDevicePresenceRegistry, DevicePresenceRegistry>();
        services.AddSingleton<ISyncTransportClientService, TcpSyncClientService>();
        services.AddSingleton<IDevicePresenceProbeService, DevicePresenceProbeService>();
        services.AddSingleton<DeviceOnlineStatusEvaluationService>();
        services.AddSingleton<IDeviceSyncTaskService, DeviceSyncTaskService>();
        services.AddSingleton<IEnrollmentRuntimeState, EnrollmentRuntimeState>();
        services.AddSingleton<ILocalNetworkAddressService, LocalNetworkAddressService>();
        services.AddSingleton<ILocalDiscoveryTransport, UdpLocalDiscoveryTransport>();
        services.AddSingleton<LocalDiscoveryHostedService>();
        services.AddSingleton<ILocalDiscoveryService>(sp => sp.GetRequiredService<LocalDiscoveryHostedService>());
        services.AddSingleton<ISyncRuntimeService, SyncRuntimeService>();
        services.AddSingleton<IDeviceEnrollmentEndpointService, DeviceEnrollmentEndpointService>();
        services.AddSingleton<IDeviceEnrollmentLocalLinkService, DeviceEnrollmentLocalLinkService>();
        services.AddSingleton<IDeviceEnrollmentRegistrationService, DeviceEnrollmentRegistrationService>();
        services.AddSingleton<IDeviceEnrollmentSnapshotService, DeviceEnrollmentSnapshotService>();
        services.AddSingleton<IDeviceEnrollmentSnapshotTransferService, DeviceEnrollmentSnapshotTransferService>();
        services.AddSingleton<IDeviceEnrollmentSnapshotImporterService, DeviceEnrollmentSnapshotImporterService>();
        services.AddSingleton<DeviceEnrollmentService>();
        services.AddSingleton<IDeviceEnrollmentService>(sp => sp.GetRequiredService<DeviceEnrollmentService>());
        services.AddSingleton<IDeviceEnrollmentLifecycleCoordinator>(sp => sp.GetRequiredService<DeviceEnrollmentService>());

        services.AddScoped<IUserLoginIdentityProjectionService, UserLoginIdentityProjectionService>();
        services.AddScoped<IUserLookupService, UserLookupService>();
        services.AddScoped<IUserDataReaderService, UserDataReaderService>();
        services.AddScoped<IUserDataPersistenceValidator, UserDataPersistenceValidationService>();
        services.AddScoped<IUserDataWriterService, UserDataWriterService>();
        services.AddScoped<IUserAccountDeletionCleanupService, UserAccountDeletionCleanupService>();
        services.AddScoped<IUserPasswordsDataMergeService, UserPasswordsDataMergeService>();
        services.AddScoped<IUserDevicesDataMergeService, UserDevicesDataMergeService>();
        services.AddScoped<ISyncRelationshipReconciliationService, SyncRelationshipReconciliationService>();
        services.AddScoped<IUserDataBundleSyncService, UserDataBundleSyncService>();
        services.AddScoped<IUserDataRecoveryCoordinator, UserDataRecoveryCoordinatorService>();
        services.AddScoped<IUserSnapshotPublisherService, UserSnapshotPublisherService>();
        services.AddScoped<IUserSnapshotInboxService, UserSnapshotInboxService>();
        services.AddScoped<IUserSnapshotMergeCoordinator, UserSnapshotMergeCoordinatorService>();
        services.AddScoped<IUserSnapshotAntiEntropyService, UserSnapshotAntiEntropyService>();
        services.AddScoped<IUserMembershipAuthorizationService, UserMembershipAuthorizationService>();
        services.AddScoped<IUserControlOperationWriterService, UserControlOperationWriterService>();
        services.AddScoped<IUserControlOperationInboxService, UserControlOperationInboxService>();
        services.AddScoped<IUserControlOperationAntiEntropyService, UserControlOperationAntiEntropyService>();
        services.AddScoped<IUserSyncKeyResolverService, UserSyncKeyResolverService>();
        services.AddScoped<IUserTombstoneGarbageCollector, UserTombstoneGarbageCollectionService>();
        services.AddScoped<IUserDeltaApplierService, UserDeltaApplierService>();
        services.AddScoped<INetworkDeltaProtocolService, NetworkDeltaProtocolService>();
        services.AddScoped<INetworkDeltaReplayService, NetworkDeltaReplayService>();
        services.AddScoped<INetworkDeltaPayloadApplierService, NetworkDeltaPayloadApplierService>();
        services.AddScoped<INetworkDeltaLifecycleService, NetworkDeltaLifecycleService>();
        services.AddScoped<IOutgoingDeltaBuilderService, OutgoingDeltaBuilderService>();
        services.AddScoped<INetworkDeltaService, NetworkDeltaService>();
        services.AddScoped<IIncomingDeltaApplierService, IncomingDeltaApplierService>();
        services.AddScoped<ISyncAuthorizationService, SyncAuthorizationService>();
        services.AddScoped<IDeviceSecurityService, DeviceSecurityService>();
        services.AddScoped<ILocalDeviceMatcherService, LocalDeviceMatcherService>();
        services.AddScoped<ISyncItemLifecycleService, SyncItemLifecycleService>();
        services.AddScoped<ISyncTargetResolverService, SyncTargetResolverService>();
        services.AddScoped<IPendingSyncActivationService, PendingSyncActivationService>();
        services.AddScoped<ISyncQueueWriterService, SyncQueueWriterService>();
        services.AddScoped<ISyncChangeQueueService, SyncChangeQueueService>();
        services.AddScoped<IUserSyncCatchUpService, UserSyncCatchUpService>();

        services.AddSingleton<SyncPeerProtocolHandler>();
        services.AddSingleton<SyncDeviceIdentityWarmupHostedService>();
        services.AddSingleton<TcpSyncServerHostedService>();
        services.AddSingleton<SyncNetworkRefreshHostedService>();
        services.AddSingleton<ISyncControlledHostedService>(sp => sp.GetRequiredService<SyncDeviceIdentityWarmupHostedService>());
        // The passive authenticated control listener belongs to backend lifetime, independently of active discovery.
        services.AddSingleton<PassiveDiscoveryHostedService>();
        services.AddSingleton<IPassiveSyncRuntime>(sp => sp.GetRequiredService<PassiveDiscoveryHostedService>());
        services.AddSingleton<ISyncControlledHostedService>(sp => sp.GetRequiredService<TcpSyncServerHostedService>());
        services.AddSingleton<ISyncControlledHostedService>(sp => sp.GetRequiredService<LocalDiscoveryHostedService>());
        services.AddSingleton<ISyncControlledHostedService>(sp => sp.GetRequiredService<SyncNetworkRefreshHostedService>());
        services.AddSingleton<IBackendHostedService>(sp => sp.GetRequiredService<RevocationDeliveryRuntimeHostedService>());

        return services;
    }


    public static IServiceCollection AddPasswordManagerLocalInteractiveServices(
        this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddTransient<IEndpoints, Endpoints>();
        services.AddScoped<IUserPasswordsService, UserPasswordsService>();
        services.AddScoped<IUserCustomColorService, UserCustomColorService>();
        services.AddScoped<IUserPasswordTagService, UserPasswordTagService>();
        services.AddScoped<IPasswordService, PasswordService>();
        services.AddScoped<ICustomUserColorService, CustomUserColorService>();
        services.AddScoped<IPasswordTagService, PasswordTagService>();
        services.AddScoped<IUserRecoverySessionService, UserRecoverySessionService>();
        services.AddScoped<IUserRegistrationService, UserRegistrationService>();
        services.AddScoped<IUserLoginService, UserLoginService>();
        services.AddScoped<AuthSessionService>();
        services.AddScoped<IAuthSessionService>(sp => sp.GetRequiredService<AuthSessionService>());
        services.AddScoped<IAuthenticatedSessionIssuer>(sp => sp.GetRequiredService<AuthSessionService>());
        services.AddScoped<ICredentialVerificationService, CredentialVerificationService>();
        services.AddScoped<IMasterPasswordRotationService, MasterPasswordRotationService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IUserSessionService, UserSessionService>();
        services.AddScoped<IUserDeletionService, UserDeletionService>();
        services.AddScoped<IRememberMeService, RememberMeService>();
        services.AddScoped<IUserProfileService, UserProfileService>();
        services.AddScoped<LocalUserDeviceLinkManager>();
        services.AddScoped<UserDeviceAccessor>();
        services.AddScoped<UserDeviceMetadataEditor>();
        services.AddScoped<ILocalDeviceSettingsService, LocalDeviceSettingsService>();
        services.AddScoped<IUserDeviceQueryService, UserDeviceQueryService>();
        services.AddScoped<IUserDeviceSettingsService, UserDeviceSettingsService>();
        services.AddScoped<IUserForkRecoveryService, UserForkRecoveryService>();
        services.AddScoped<IUserDeviceDisconnectionService, UserDeviceDisconnectionService>();
        services.AddScoped<IUserRecoveryJournalService, UserRecoveryJournalService>();
        services.AddSingleton<UserRecoveryJournalHostedService>();
        services.AddSingleton<IBackendHostedService>(sp => sp.GetRequiredService<UserRecoveryJournalHostedService>());
        services.AddScoped<ISelfDiagnosticsService, SelfDiagnosticsService>();
        services.AddScoped<IDeviceService, DeviceService>();

        services.AddMemoryCache();
        services.AddSingleton<SafeMemoryCache>();
        services.AddSingleton<ITokenService, TokenService>();
        services.AddSingleton<IKeyVaultService, KeyVaultService>();
        services.AddSingleton<IDataCachingService, DataCachingService>();
        services.AddSingleton<IInteractiveSensitiveStateResetter, InteractiveSensitiveStateResetService>();

        services.AddSingleton<DevicePresencePollingHostedService>();
        services.AddSingleton<IInteractiveBackendHostedService>(sp => sp.GetRequiredService<DevicePresencePollingHostedService>());
        services.AddSingleton<ExpiredEntriesPurgeHostedService>();
        services.AddSingleton<IInteractiveBackendHostedService>(sp => sp.GetRequiredService<ExpiredEntriesPurgeHostedService>());

        return services;
    }
}
