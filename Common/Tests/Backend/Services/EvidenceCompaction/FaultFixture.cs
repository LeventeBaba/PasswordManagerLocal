using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSec.Cryptography;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Persistence;
using PasswordManagerLocal.Common.Backend.Repositories;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Sync.Snapshots;
using PasswordManagerLocal.Common.Tests.Fakes.Devices;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using NSecKey = NSec.Cryptography.Key;

namespace PasswordManagerLocal.Common.Tests.Backend.Services.EvidenceCompaction;

internal sealed class FaultFixture : IAsyncDisposable
{
    private readonly RecoveryTestMaterial _material = new();
    private readonly NSecKey _signing = NSecKey.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters());
    private readonly EncryptionKey _key = EncryptionKey.Create();
    public required SqliteRepositoryTestDatabase Db { get; init; }
    public Guid UserId => _material.UserId;
    public FakeDeviceIdentityService Origin { get; private set; } = null!;
    public UserLifecycleCoordinatorService Lifecycle { get; } = new();
    public UserSyncFault Fault { get; private set; } = null!;
    public UserSyncSnapshot HealthyRow { get; private set; } = null!;
    public UserSnapshotEnvelope HealthyEnvelope { get; private set; } = null!;
    public UserSnapshotEnvelope OlderEnvelope { get; private set; } = null!;
    public UserRevisionKnowledge Knowledge { get; private set; } = null!;
    public UserMembershipAuthorizationService MembershipFor(SqliteSession session) => new(
        new UserMembershipAuthorizationRepository(session), new UserOriginRemovalCutoffRepository(session), Origin);


    public static async Task<FaultFixture> CreateAsync()
    {
        var fixture = new FaultFixture { Db = await SqliteRepositoryTestDatabase.CreateAsync() };
        try { await fixture.InitializeAsync(); return fixture; }
        catch { await fixture.DisposeAsync(); throw; }
    }


    private async Task InitializeAsync()
    {
        Origin = RecoveryTestMaterial.CreateIdentity(Guid.NewGuid(), Guid.NewGuid(), _signing);
        Origin.AgreementPublicKey = new byte[32]; Origin.FingerprintHex = new string('B', 64);
        using var bundle = _material.CreateBundle("fault-compaction", RecoveryTestMaterial.Version(1000, Origin.LocalDeviceId, Origin.OriginInstanceId));
        var user = await _material.EncryptUserAsync(bundle, _key);
        await Db.Users.AddAsync(user); await Db.UnitOfWork.FlushWritesAsync();
        await MembershipFor(Db.UnitOfWork).CreateGenesisAsync(user); await Db.UnitOfWork.FlushWritesAsync();
        OlderEnvelope = await _material.CreateEnvelopeAsync(bundle, _key, Origin, 5);
        HealthyEnvelope = await _material.CreateEnvelopeAsync(bundle, _key, Origin, 6);
        HealthyRow = RecoveryTestMaterial.CreateSnapshotRow(HealthyEnvelope, UserSyncSnapshotStatus.MergedReceipt);
        await Db.UserSyncSnapshots.AddAsync(HealthyRow);
        Knowledge = new UserRevisionKnowledge
        {
            UserId = UserId, OriginDeviceId = Origin.LocalDeviceId, OriginInstanceId = Origin.OriginInstanceId,
            UserKeyEpoch = 1, HighestStoredRevision = 6, HighestMergedRevision = 6,
            HighestStoredSnapshotHash = HealthyRow.SnapshotHash.ToArray()
        };
        await Db.UserRevisionKnowledge.AddAsync(Knowledge);
        var faults = new UserSyncFaultService(Db.UserSyncFaults);
        await faults.RecordAsync(new UserSyncFaultDescriptor
        {
            UserId = UserId, Scope = UserSyncFaultScope.SnapshotOrigin, Kind = UserSyncFaultKind.IncomingIntegrityFailure,
            Status = UserSyncHealthStatus.Isolated, OriginDeviceId = Origin.LocalDeviceId, OriginInstanceId = Origin.OriginInstanceId,
            KeyEpoch = 1, MembershipEpoch = 1, OriginRevision = 5, ObservedHash = OlderEnvelope.SnapshotHash.ToArray(),
            ExpectedHash = Hashing.SHA256Hash([7]), AffectedComponent = "Passwords", DiagnosticCode = "helyreállított-hibás-forrás", BlocksMerge = true
        });
        await Db.UnitOfWork.FlushWritesAsync();
        await faults.MarkOriginRecoveredAsync(UserId, Origin.LocalDeviceId, Origin.OriginInstanceId, 1, 6);
        await Db.UnitOfWork.FlushWritesAsync();
        Fault = (await Db.UserSyncFaults.ListForUserAsync(UserId)).Single();
    }


    public async ValueTask DisposeAsync()
    {
        await Db.DisposeAsync(); _key.Dispose(); _signing.Dispose(); _material.Dispose();
    }
}
