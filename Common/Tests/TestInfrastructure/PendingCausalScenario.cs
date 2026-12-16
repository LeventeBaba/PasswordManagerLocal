using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Models.Encrypted;
using PasswordManagerLocal.Common.Backend.Services;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSec.Cryptography;
using PasswordManagerLocal.Common.Backend.Abstractions.Security;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Devices;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Recovery;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Sync.ControlOperations;
using PasswordManagerLocal.Common.Backend.Sync.Snapshots;
using System.Security.Cryptography;

using static PasswordManagerLocal.Common.Tests.TestInfrastructure.CausalCollectionTestSupport;

namespace PasswordManagerLocal.Common.Tests.TestInfrastructure;

internal sealed class PendingCausalScenario : IDisposable, IAsyncDisposable
{
    private readonly RecoveryTestMaterial _material = new();
    private readonly Key _peerSigningKey = NSec.Cryptography.Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters());
    private readonly BackendTestHost? _fastHost;
    private readonly ProductionSyncTestHost? _sqliteHost;
    private AsyncServiceScope? _scope;
    private ObservedLifecycleCoordinator? _observedLifecycle;
    private PendingCausalScenario(BackendTestHost? fastHost, ProductionSyncTestHost? sqliteHost = null, AsyncServiceScope? scope = null)
    { _fastHost = fastHost; _sqliteHost = sqliteHost; _scope = scope; }
    public BackendTestHost Host => _fastHost ?? throw new InvalidOperationException("This scenario uses SQLite services.");
    public IServiceProvider Services => _scope?.ServiceProvider ?? Host.Services;
    public ProductionSyncTestHost SqliteHost => _sqliteHost ?? throw new InvalidOperationException("This scenario uses the fast fixture.");
    public Task ObserveNextLifecycleAttempt() => (_observedLifecycle ?? throw new InvalidOperationException("Lifecycle observation requires SQLite.")).Arm();


    public async Task CloseScopeForRestartAsync()
    {
        if (_scope is not AsyncServiceScope scope) return;
        await scope.DisposeAsync(); _scope = null;
    }
    public EncryptionKey Key { get; } = EncryptionKey.Create();
    public Guid UserId => _material.UserId;
    public Guid OlderDeletionId { get; } = Guid.NewGuid();
    public UserSyncSnapshot PendingRow { get; private set; } = null!;
    public UserSyncSnapshot LaterAnchorRow { get; private set; } = null!;
    public UserRevisionKnowledge PendingKnowledge { get; private set; } = null!;

    public static async Task<PendingCausalScenario> CreateAsync()
    {
        var scenario = new PendingCausalScenario(new BackendTestHost());
        try { await scenario.InitializeAsync(); return scenario; }
        catch { scenario.Dispose(); throw; }
    }


    public static async Task<PendingCausalScenario> CreateSqliteAsync()
    {
        var host = await ProductionSyncTestHost.CreateAsync(configureServices: services =>
            services.Replace(ServiceDescriptor.Singleton<IUserLifecycleCoordinator>(provider => new ObservedLifecycleCoordinator(
                new UserLifecycleCoordinatorService(provider.GetRequiredService<ICriticalControlIngressStore>())))));
        var scope = host.Services.CreateAsyncScope();
        var scenario = new PendingCausalScenario(null, host, scope);
        scenario._observedLifecycle = (ObservedLifecycleCoordinator)host.Services.GetRequiredService<IUserLifecycleCoordinator>();
        try { await scenario.InitializeAsync(); return scenario; }
        catch { await scenario.DisposeAsync(); throw; }
    }


    private async Task InitializeAsync()
    {
        var services = Services;
        var origin = services.GetRequiredService<IDeviceIdentityService>();
        var peer = RecoveryTestMaterial.CreateIdentity(Guid.NewGuid(), Guid.NewGuid(), _peerSigningKey);
        peer.AgreementPublicKey = new byte[32]; peer.FingerprintHex = new string('A', 64);
        var version = RecoveryTestMaterial.Version(1_700_000_000_000, origin.LocalDeviceId, origin.OriginInstanceId);
        using var bundle = _material.CreateBundle("causal-pending", version);
        var olderReference = new TombstoneCausalReference
        {
            OriginDeviceId = origin.LocalDeviceId, OriginInstanceId = origin.OriginInstanceId,
            UserKeyEpoch = 1, MembershipEpoch = 2, OriginRevision = 1
        };
        bundle.UserPasswordsData.DeletedPasswords.Add(new DeletedPasswordData
        {
            Id = OlderDeletionId, Version = version, DeletedAt = DateTime.UnixEpoch, CausalReference = olderReference
        });
        services.GetRequiredService<IUserDataBundleIntegrityService>().RebuildInitialIntegrity(bundle);
        var older = await _material.CreateEnvelopeAsync(bundle, Key, origin, 1, keyEpoch: 1, membershipEpoch: 2);
        var pending = await _material.CreateEnvelopeAsync(bundle, Key, peer, 1, keyEpoch: 1, membershipEpoch: 2,
            coverage: [Coverage(older)]);
        bundle.UserPasswordsData.DeletedPasswords.Add(new DeletedPasswordData
        {
            Id = Guid.NewGuid(), Version = version with { LogicalCounter = 1 }, DeletedAt = DateTime.UnixEpoch,
            CausalReference = new TombstoneCausalReference
            {
                OriginDeviceId = origin.LocalDeviceId, OriginInstanceId = origin.OriginInstanceId,
                UserKeyEpoch = 2, MembershipEpoch = 2, OriginRevision = 7
            }
        });
        services.GetRequiredService<IUserDataBundleIntegrityService>().RebuildInitialIntegrity(bundle);
        var later = await _material.CreateEnvelopeAsync(bundle, Key, origin, 7, keyEpoch: 2, membershipEpoch: 2,
            coverage: [Coverage(pending), Coverage(older)]);
        var peerReceipt = await _material.CreateEnvelopeAsync(bundle, Key, peer, 2, keyEpoch: 2, membershipEpoch: 2,
            coverage: [Coverage(later), Coverage(older), Coverage(pending)]);
        var user = await _material.EncryptUserAsync(bundle, Key, keyEpoch: 2, membershipEpoch: 1);
        user.KeyEpoch = 1;
        var membership = services.GetRequiredService<IUserMembershipAuthorizationService>();
        await membership.CreateGenesisAsync(user);
        var additionPayload = UserControlOperationEnvelopeUtil.CreateDeviceAdditionPayload(UserId, 1, 1,
            peer.LocalDeviceId, peer.OriginInstanceId, peer.SignPublicKey, peer.AgreementPublicKey,
            peer.FingerprintHex, peer.DeviceType);
        var addition = new UserControlOperationEnvelope
        {
            OperationId = Guid.NewGuid(), UserId = UserId, OperationType = UserControlOperationType.DeviceAddition,
            OriginDeviceId = origin.LocalDeviceId, OriginInstanceId = origin.OriginInstanceId, OriginSequence = 1,
            PreviousKeyEpoch = 1, ResultingKeyEpoch = 1, PreviousMembershipEpoch = 1, ResultingMembershipEpoch = 2,
            CreatedAtUtc = DateTimeOffset.UtcNow, OperationPayload = UserControlOperationEnvelopeUtil.SerializeDeviceAdditionPayload(additionPayload)
        };
        UserControlOperationEnvelopeUtil.FillOriginAuthentication(addition, origin);
        await membership.AuthorizeAdditionAsync(additionPayload, addition.OperationId, addition.OperationHash, addition.CreatedAtUtc);
        user.KeyEpoch = 2; user.MembershipEpoch = 2; user.GenerateIntegrityHash();
        if (_sqliteHost is not null)
        {
            var raw = Key.ExportCopy();
            try { user.SavedKey = services.GetRequiredService<IKeyProtector>().Protect(raw); }
            finally { CryptographicOperations.ZeroMemory(raw); }
            user.GenerateIntegrityHash();
        }
        await services.GetRequiredService<IUserRepository>().AddAsync(user);
        await services.GetRequiredService<IUserControlOperationRepository>().AddAsync(UserControlOperationMapping.ToStoredOperation(
            addition, UserControlOperationEnvelopeUtil.Serialize(addition), UserControlOperationStatus.Applied, addition.CreatedAtUtc, addition.CreatedAtUtc));
        await services.GetRequiredService<IUnitOfWork>().FlushWritesAsync();
        if (_sqliteHost is not null)
        {
            var local = new LocalUserDevice { UserId = UserId, LocalDeviceIdentityId = origin.LocalDeviceId, IsSyncOn = false };
            local.GenerateIntegrityHash(); await services.GetRequiredService<ILocalUserDeviceRepository>().AddAsync(local);
            await services.GetRequiredService<IUserControlStateRepository>().AddAsync(new UserControlState
            {
                UserId = UserId, LocalOriginInstanceId = origin.OriginInstanceId, AppliedKeyEpoch = 1,
                AppliedMembershipEpoch = 2, NextOriginSequence = 2
            });
            await services.GetRequiredService<IUnitOfWork>().FlushWritesAsync();
            await services.GetRequiredService<IUserControlOperationWriterService>().CreateAppliedKeyEpochReplacementAsync(user, 1);
            await services.GetRequiredService<IUserCanonicalHealthService>().UpdateCheckpointAsync(user);
            await services.GetRequiredService<IUnitOfWork>().FlushWritesAsync();
        }
        var snapshots = services.GetRequiredService<IUserSyncSnapshotRepository>();
        PendingRow = RecoveryTestMaterial.CreateSnapshotRow(pending, UserSyncSnapshotStatus.Pending);
        LaterAnchorRow = RecoveryTestMaterial.CreateSnapshotRow(later, UserSyncSnapshotStatus.LocalPublished);
        foreach (var row in new[] { RecoveryTestMaterial.CreateSnapshotRow(older, UserSyncSnapshotStatus.LocalPublished),
                     PendingRow, LaterAnchorRow, RecoveryTestMaterial.CreateSnapshotRow(peerReceipt, UserSyncSnapshotStatus.MergedReceipt) })
        {
            await membership.VerifySnapshotAuthorAsync(UserSnapshotEvidenceUtil.DeserializeExact(row));
            await snapshots.AddAsync(row);
            var knowledge = new UserRevisionKnowledge
            {
                UserId = UserId, OriginDeviceId = row.OriginDeviceId, OriginInstanceId = row.OriginInstanceId,
                UserKeyEpoch = row.UserKeyEpoch, HighestStoredRevision = row.OriginRevision,
                HighestStoredSnapshotHash = row.SnapshotHash.ToArray(), HighestMergedRevision = row.OriginRevision
            };
            if (row == PendingRow) PendingKnowledge = knowledge;
            await services.GetRequiredService<IUserRevisionKnowledgeRepository>().AddAsync(knowledge);
        }
        await services.GetRequiredService<IUserSyncStateRepository>().AddAsync(new UserSyncState
        {
            UserId = UserId, LocalOriginInstanceId = origin.OriginInstanceId, NextOriginRevision = 8
        });
        await services.GetRequiredService<IUnitOfWork>().FlushWritesAsync();
    }


    private static UserSnapshotCoverageEntry Coverage(UserSnapshotEnvelope envelope) => new()
    {
        OriginDeviceId = envelope.OriginDeviceId, OriginInstanceId = envelope.OriginInstanceId,
        UserKeyEpoch = envelope.UserKeyEpoch, OriginRevision = envelope.OriginRevision
    };


    public void SignPending(UserSnapshotEnvelope envelope) => UserSnapshotEnvelopeUtil.FillOriginAuthentication(envelope,
        RecoveryTestMaterial.CreateIdentity(envelope.OriginDeviceId, envelope.OriginInstanceId, _peerSigningKey));


    public void SignPeerControl(UserControlOperationEnvelope envelope)
    {
        envelope.OriginDeviceId = PendingRow.OriginDeviceId; envelope.OriginInstanceId = PendingRow.OriginInstanceId;
        UserControlOperationEnvelopeUtil.FillOriginAuthentication(envelope, RecoveryTestMaterial.CreateIdentity(
            envelope.OriginDeviceId, envelope.OriginInstanceId, _peerSigningKey));
    }


    public void Dispose() { _fastHost?.Dispose(); Key.Dispose(); _peerSigningKey.Dispose(); _material.Dispose(); }


    public async ValueTask DisposeAsync()
    {
        await CloseScopeForRestartAsync();
        if (_sqliteHost is not null) await _sqliteHost.DisposeAsync();
        Dispose();
    }
}
