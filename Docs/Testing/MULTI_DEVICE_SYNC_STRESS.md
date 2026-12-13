# Multi-device synchronization tests

The synchronization suites use production services with isolated SQLite vaults, encrypted snapshots, signed authority, revision knowledge, queues, and protocol handlers. [ProductionSyncTestHost](../../Common/Tests/TestInfrastructure/ProductionSyncTestHost.cs) replaces OS transport with authenticated in-process transport. [MultiDeviceSyncStressFixture](../../Common/Tests/Backend/Services/MultiDeviceSyncStressFixture.cs) shares enrollment, topology, restart, healing, and convergence helpers across three-device Demo scenarios.

## Opt-in scenarios

Synchronization cases require `PASSWORDMANAGERLOCAL_SYNC_STRESS=1`; wire-limit cases require `PASSWORDMANAGERLOCAL_SECURITY_STRESS=1`. Without their opt-in flag, these tests report inconclusive before exercising the workload. Normal suite filters exclude `SyncStress`, `SyncStressExtended`, and `SecurityStress`.

| Suite / scenario | Category | Seeds / setup | Coverage |
| --- | --- | --- | --- |
| [MultiDeviceConvergenceStressTests](../../Common/Tests/Backend/Services/MultiDeviceConvergenceStressTests.cs) | `SyncStress` | `1701`, `20261111`; three devices | Partitions, concurrent writes, edit/delete races, tags/colors, relay, failed transfer/retry, persistent restart, chain/mesh convergence |
| [MultiDeviceRuntimeEligibilityStressTests](../../Common/Tests/Backend/Services/MultiDeviceRuntimeEligibilityStressTests.cs) | `SyncStress` | `20261115`, `7719`; three devices | Offline eligibility, peer disable/re-enable, duplicate wake-ups, controlled-service failure/retry, persisted restart decisions |
| [MultiDeviceAdversarialChurnStressTests](../../Common/Tests/Backend/Services/MultiDeviceAdversarialChurnStressTests.cs) | `SyncStressExtended` | `271828`, `314159`; three devices | Stale third replica, 12 quota-bounded write/partition waves, relay restart, queue loss, anti-entropy recovery, second partition/convergence, no resurrection |
| [LockedRelayRestart](../../Common/Tests/Backend/Services/Relay/LockedRelaySyncTests.cs) | `SyncStressExtended` | Three-device scenario | Pending signed-envelope custody across locked relay restart, indirect merge, and merge after unlock |
| [EnrollmentRemovalCycles](../../Common/Tests/Backend/Services/Storage/DatabaseGrowthBaselineTests.cs) | `SyncStressExtended`, `DatabaseGrowthBaseline` | Four enrollment/removal cycles | Bounded live membership with retained historical-authority measurements |
| [BoundedStorageGrowthStressTests](../../Common/Tests/Backend/Persistence/BoundedStorageGrowthStressTests.cs) | `SyncStressExtended`, `BoundedGrowth` | Seed `1701`; file-backed vault per collection; reduced 32 KiB category budgets | Structural history exhaustion and repeated refusal across snapshot/origin, control/membership, revocation/debt and recovery/fault collections |
| [RecoveredCanonicalPublication](../../Common/Tests/Backend/Services/Recovery/RecoveredSnapshotSyncTests.cs) | `SyncStressExtended`, `Recovery`, `TransactionHardening` | Enrolled pair; latest edit published before root damage | Old-session rejection and recovered credential after fresh login, exact pending snapshot across locked restart, and merge without redelivery |
| [ThreeDevices_DelayedDeliveryAndLockedRecipientRestart](../../Common/Tests/Backend/Services/AuthenticatedForkRemovalTests.cs) | `SyncStressExtended`, `DeviceRemoval` | Three enrolled installations; one locked recipient restarted before delivery | Signed fork exclusion, delayed removal delivery across a locked-recipient restart |
| [EvidenceCompaction_RepeatedDuplicateArrivals](../../Common/Tests/Backend/Services/EvidenceCompaction/RevocationEvidenceCompactionTests.cs) | `SyncStressExtended`, `EvidenceCompaction`, `BoundedGrowth` | Three peers; file-backed vault; 64 duplicate-proof rounds | Cross-session schema visibility, stable row counts and storage charges after authenticated evidence reclamation |
| [TcpEnrollment_EnforcesSnapshotByteLimitBeforeImport](../../Common/Tests/Backend/Services/Adversarial/EnrollmentTcpAdmissionAndCommitTests.cs) | `SecurityStress` | At-limit and oversized payload cases | Enrollment snapshot byte admission before import |
| [ProductionTcp_EnforcesAggregateDeltaBytes](../../Common/Tests/Backend/Services/Adversarial/SyncTcpAndAuthorizationTests.cs) | `SecurityStress` | At-limit and oversized aggregate cases | Total bytes admitted during one TCP delta exchange |
| [ProductionTcp_GlobalLimitAppliesAcrossDistinctLoopbackSources](../../Common/Tests/Backend/Services/Adversarial/SyncTcpAndAuthorizationTests.cs) | `SecurityStress` | Multiple loopback source addresses | Global connection limit across distinct sources |

Three-device Demo cases enroll independent installations; databases are not cloned. Enrollment preflight propagates signed membership before partitioning. Reachable edges are explicit. Queue-loss scenarios remove queue bookkeeping while retaining the durable signed snapshots needed for anti-entropy. The Demo permits three active devices and 20 live passwords per account. The extended churn test uses one new active entry per wave, plus competing edits and limited stale-replica additions, to retain 12 waves and both quiescence epochs without exceeding the quota. Five-device topology coverage belongs to the full edition.

Convergence assertions compare logical IDs, metadata, secrets, tags/colors, deletion state, and queue drain as applicable. Independent writes must survive; competing versions can resolve to one deterministic winner. Seeds fix intended operations/topologies, not thread scheduling. Three-device convergence/runtime cases allow 12 minutes per seed; extended churn allows 20 minutes per seed.

## Commands

On Windows, double-click [Tools/Run-Common-Stress-Tests.bat](../../Tools/Run-Common-Stress-Tests.bat) to restore/build Common.Tests and run all three opt-in categories in Debug, including every declared seed and data row. The runner enables both flags only in test-host processes, resolves the solution relative to its own location, shows console output and saves TRX results under `artifacts/test-results/common-stress`. It returns the test command's exit code and keeps the window open for review.

```bat
Tools\Run-Common-Stress-Tests.bat
Tools\Run-Common-Stress-Tests.bat Release
Tools\Run-Common-Stress-Tests.bat Debug --no-pause
```

`--no-pause` is useful from a terminal or automation. A security scenario may still report inconclusive if the operating system does not provide multiple loopback source addresses; the runner does not bypass that capability check. Review the final test summary and TRX files for skipped/inconclusive cases.

Commands use PowerShell from the repository root after a Debug build. `--environment` enables stress only in test hosts.

```powershell
# Both synchronization stress categories, including extended relay/membership cases.
dotnet test .\Common\Tests\PasswordManagerLocal.Common.Tests.csproj -c Debug --no-build --no-restore --environment 'PASSWORDMANAGERLOCAL_SYNC_STRESS=1' --filter 'TestCategory=SyncStress|TestCategory=SyncStressExtended' --logger 'trx;LogFilePrefix=sync-stress'

# Standard convergence and runtime eligibility.
dotnet test .\Common\Tests\PasswordManagerLocal.Common.Tests.csproj -c Debug --no-build --no-restore --environment 'PASSWORDMANAGERLOCAL_SYNC_STRESS=1' --filter 'TestCategory=SyncStress'

# Extended adversarial churn, locked relay, and membership measurement.
dotnet test .\Common\Tests\PasswordManagerLocal.Common.Tests.csproj -c Debug --no-build --no-restore --environment 'PASSWORDMANAGERLOCAL_SYNC_STRESS=1' --filter 'TestCategory=SyncStressExtended'

# One class, retaining all of its declared data rows.
dotnet test .\Common\Tests\PasswordManagerLocal.Common.Tests.csproj -c Debug --no-build --no-restore --environment 'PASSWORDMANAGERLOCAL_SYNC_STRESS=1' --filter 'FullyQualifiedName~MultiDeviceAdversarialChurnStressTests'
```

The fixed seeds and healing-pass limits are part of regression coverage. Failures identify the seed, step/wave, topology, device, authority state, queue state, and transport observations. Investigate that state before changing retry ceilings or expected convergence.

## Supporting regression suites

| Area | Test suites |
| --- | --- |
| Committed eligibility and lifecycle | `SyncRuntimeEligibilityTests`, `SyncRuntimeCommittedTransitionTests`, `SyncRuntimeServiceTests`, `SyncRuntimeResilienceTests` |
| Worker/network behavior | `DeviceSyncTaskServiceTests`, `NetworkSignatureChangeTrackerTests`, `SyncNetworkRefreshExecutionProfileTests`, `LocalDiscoveryNetworkLeaseTests` |
| Revocation and deletion | `RevocationReceiptServiceTests`, `AccountLifecycleSyncTests`, `RevocationDeliverySyncTests`, `RevocationRestartBeforeExportTests` |
| Recovery durability/concurrency | `UserDataRecoveryCoordinatorTests`, `AutomaticRecoveryTriggerTests`, `UserRecoverySessionServiceTests`, lifecycle and tombstone suites |
| Android ownership/restoration | `AndroidRuntimeAttachmentTests`, `AndroidRuntimeDatabaseResetTests`, `AndroidRuntimeCleanupTests`, `AndroidBackgroundRuntimeTests`, `AndroidFrontendChangeDeliveryTests`, `AndroidBackgroundRestorationPolicyTests`, `AndroidServiceStartStateMachineTests` |
| Windows ownership/IPC | `WindowsAgentBackendRuntimeOwnerTests`, `WindowsBackgroundSyncCoordinatorTests`, Windows IPC and Endpoint RPC suites |

```powershell
dotnet test .\Common\Tests\PasswordManagerLocal.Common.Tests.csproj -c Debug --no-build --no-restore --filter 'FullyQualifiedName~SyncRuntime|FullyQualifiedName~DeviceSyncTaskServiceTests|FullyQualifiedName~NetworkSignatureChangeTrackerTests'
dotnet test .\Common\Tests\PasswordManagerLocal.Common.Tests.csproj -c Debug --no-build --no-restore --filter 'FullyQualifiedName~RevocationReceiptServiceTests|FullyQualifiedName~CriticalIngressStorageTests|FullyQualifiedName~RevocationReceiptDeliveryTests|FullyQualifiedName~RevocationEvidenceCompactionTests|FullyQualifiedName~RevocationEvidencePaginationTests|FullyQualifiedName~FinalDeletionReceipt_RestartBeforeExport|FullyQualifiedName~UserDataRecoveryCoordinatorTests|FullyQualifiedName~RecoveryConcurrencyAndDurabilityTests'
dotnet test .\Common\Tests\PasswordManagerLocal.Common.Tests.csproj -c Debug --no-build --no-restore --filter 'FullyQualifiedName~AndroidFrontendChangeDeliveryTests|FullyQualifiedName~AndroidBackgroundRuntimeTests|FullyQualifiedName~AndroidRuntimeCleanupTests|FullyQualifiedName~AndroidRuntimeAttachmentTests|FullyQualifiedName~AndroidRuntimeDatabaseResetTests|FullyQualifiedName~AndroidBackgroundRestorationPolicyTests|FullyQualifiedName~AndroidServiceStartStateMachineTests'
dotnet test .\Windows\Tests.IPC\PasswordManagerLocal.Windows.Tests.IPC.csproj -c Debug --no-build --no-restore
dotnet test .\Windows\Tests.EndpointRpc\PasswordManagerLocal.Windows.Tests.EndpointRpc.csproj -c Debug --no-build --no-restore
```

## Fixture ownership and deterministic boundaries

`ProductionSyncTestHost` owns its post-login consumer, protocol workers, temporary database directory, and service provider. Restart preserves the on-disk vault/installation identity and creates a new host. Disposal joins owned work before releasing services/files.

`SqliteProviderInitializerTests` keeps guarded SQLite connections open while initializing another fixture, concurrently requesting initialization, invoking the package's late initialization path and forcing full garbage collections. Both pooled and unpooled reopen must retain working admission callbacks and committed writes. A source guard requires application and fixture registration to pass through the single process initializer. This regression targets the Linux CI test-host crash caused by a collected provider callback; it belongs to the normal suite.

`ControlledDelayTimeProvider` gates one-shot supervisor delays. Explicit signals/gates control startup, shutdown, retry, and recovery fault injection. Production app code has no test fault switches.

Initial-read gate release makes deferred post-login reconciliation runnable; it does not join the consumer. Tests measuring unchanged canonical state during rejected admission use the existing per-user lifecycle coordinator around the baseline, requests, and readback. Nested inbox calls remain reentrant and execute real transactions. Ordinary transfer idleness alone does not establish canonical-write idleness.

The historical-budget stress scenario uses `SqliteStorageFileFixture` for each collection, and the repeated evidence-compaction stress scenario uses that same bounded file-backed fixture through `SqliteRepositoryTestDatabase.CreateFileBackedAsync`. Setup, independent readers, budget changes, receipt application, measurements and compaction sessions address each scenario's initialized persistent database image. Ordinary repository fixtures retain their shared-memory default. A fast repository regression verifies committed user data and the deletion-barrier table through independently opened file-backed sessions.

Partial test classes are grouped by behavior under `AccountLifecycle`, `Adversarial`, `FailureInjection`, `Recovery`, `Relay`, `RevocationDelivery`, `Runtime`, `Storage`, `StorageSecurity`, `EvidenceCompaction`, and `CausalGc`. Each file retains the matching primary type name. SDK default compile inclusion discovers those files without explicit project entries.

## Storage baselines

The `DatabaseGrowthBaseline` category uses [SqliteStorageMeasurement](../../Common/Tests/TestInfrastructure/Storage/SqliteStorageMeasurement.cs) to capture main/WAL/SHM/journal lengths, page/freelist counts, journal mode, every persistent table's row count, and aggregate BLOB lengths. Explicit PASSIVE checkpoint samples record busy/log/checkpointed-frame status. Output contains counts and lengths rather than plaintext vault data or keys.

Workloads cover unchanged synchronization, repeated discovery, bounded live-data edits/remote merges, receipt/custody exchanges, enrollment/removal, recovery attempts, rejected authentication/malformed envelopes, backend restart, control anti-entropy, and causal tombstone collection. No-op/admission cases assert idempotence; fixed-origin cases check applicable snapshot row bounds. Membership churn retains signed history rather than deleting evidence to meet a file-size assertion.

```powershell
dotnet test .\Common\Tests\PasswordManagerLocal.Common.Tests.csproj -c Debug --no-build --no-restore --filter 'TestCategory=DatabaseGrowthBaseline&TestCategory!=SyncStressExtended' --logger 'console;verbosity=normal' --logger 'trx;LogFilePrefix=storage-baseline'
dotnet test .\Common\Tests\PasswordManagerLocal.Common.Tests.csproj -c Debug --no-build --no-restore --environment 'PASSWORDMANAGERLOCAL_SYNC_STRESS=1' --filter 'TestCategory=DatabaseGrowthBaseline' --logger 'trx;LogFilePrefix=storage-baseline-complete'
```

Stable file size or row count does not establish a lifetime storage bound. BLOBs can grow within fixed rows; SQLite can reuse free pages or retain allocated space after deletion. Connection closure can checkpoint/remove WAL sidecars. Interpret row/BLOB totals, allocated/used-page estimates, and sidecar/checkpoint samples together.

## Storage capacity tests

The same measurement helper also captures charged category usage, category capacities, the main-page ceiling, auto-checkpoint configuration and retained-journal target. The [admission inventory](../Architecture/APPLICATION.md#storage-admission-and-limits) defines their meaning, hard native limits and platform-validation scope.

| Category / suite | Assertions |
| --- | --- |
| `StorageBudget` / `SqliteStorageBudgetTests` | Every application table has insert/update/delete guards; finite row sizes and profile count; byte growth and UTF-8 accounting; savepoint/outer rollback; no failed-flush notifications; no-growth upsert; deletion/cascade releases; restart does not reset usage; conservative analyzer preserves barriers |
| `StorageBudget` / service regressions | Valid signed snapshot rejected at capacity cannot advance knowledge or alter canonical data; exhausted revocation reserve preserves pending deletion/barrier without an applied receipt; local mutations retain the preceding committed vault/checkpoint |
| `SecurityIngress` | Failed initial control admission retains the exact received envelope and blocks affected-profile access across reopen/restart; no author verification before custody when the ingress budget is full; duplicates stabilize; invalid signatures release their temporary fence; completion requires durable proof; post-commit cleanup failure/retry; prerequisite epoch bounds and control-scope retirement; unaffected-profile access and real receipt/barrier recovery |
| `StorageBudget` / codec and AES tests | Exact stream limits, repeated reads/writes and trailing input; forged oversized frame header rejected before renting buffers |
| `StoragePhysical` | Per-open configuration, competing logical writers, actual SQLITE_FULL rollback and freelist reuse; native commit overshoot/pinned-reader WAL limits; rollback-journal and shared-memory limits; shared temporary-file allowance and release; encrypted pooled reopen/rekey; bounded incremental reclamation preserves evidence; older images avoid automatic rewrite |
| `WalPressure` (also `StoragePhysical`) | Pinned-reader write refusal and stable rejected retries across connection/factory reopen; admission on every table and accounting path; independent-clock failure; already-open session retry and notification behavior; forced spills within one transaction and rollback; incomplete schema/unconfigured-handle rejection; encrypted URI filenames and pooled reopen |
| `MigrationStorage` | Bounded copy admission, existing-slot preservation, cancellation and changed input length, schema-upgrade workspace refusal and retry, and resumed promotion after the configuration fence |
| `StorageAuxiliary` | Repeated replacement/cleanup failures reuse one settings slot across store recreation; committed values survive; legacy orphan cleanup preserves unrelated files; cancellation cannot remove another writer's slot; physical competing settings/key initializers; key-recovery files survive unavailable/invalid configuration; protected-key size rejection; finite debug-log bytes/count across restarts and competing writers, UTF-8 truncation and lock contention |
| `BoundedGrowth` | Finite reduced budgets, then repeated rejected admissions without additional persistent rows or charges; structural rows test admission independently of cryptographic authorization |

```powershell
dotnet test .\Common\Tests\PasswordManagerLocal.Common.Tests.csproj -c Debug --no-build --no-restore --filter 'TestCategory=StorageBudget' --logger 'trx;LogFilePrefix=storage-budget'
dotnet test .\Common\Tests\PasswordManagerLocal.Common.Tests.csproj -c Debug --no-build --no-restore --filter 'TestCategory=SecurityIngress' --logger 'trx;LogFilePrefix=security-ingress'
dotnet test .\Common\Tests\PasswordManagerLocal.Common.Tests.csproj -c Debug --no-build --no-restore --filter 'TestCategory=StoragePhysical' --logger 'trx;LogFilePrefix=storage-physical'
dotnet test .\Common\Tests\PasswordManagerLocal.Common.Tests.csproj -c Debug --no-build --no-restore --filter 'TestCategory=WalPressure' --logger 'trx;LogFilePrefix=wal-pressure'
dotnet test .\Common\Tests\PasswordManagerLocal.Common.Tests.csproj -c Debug --no-build --no-restore --filter 'TestCategory=MigrationStorage' --logger 'trx;LogFilePrefix=migration-storage'
dotnet test .\Common\Tests\PasswordManagerLocal.Common.Tests.csproj -c Debug --no-build --no-restore --filter 'TestCategory=StorageAuxiliary' --logger 'trx;LogFilePrefix=storage-auxiliary'
dotnet test .\Common\Tests\PasswordManagerLocal.Common.Tests.csproj -c Debug --no-build --no-restore --environment 'PASSWORDMANAGERLOCAL_SYNC_STRESS=1' --filter 'TestCategory=BoundedGrowth' --logger 'trx;LogFilePrefix=bounded-growth'
```

The pinned-reader test verifies that a PASSIVE checkpoint leaves frames outstanding while a reader holds its snapshot. The WAL-pressure suite uses reduced thresholds and a controlled monotonic clock to exercise refusal, throttled maintenance and resumption without sleeps. The spill workload uses a small SQLite page cache in its isolated connection. These pressure tests assert stable rejected retries and transactional state preservation. The separate `SqliteBoundedVfsTests` deliberately set the pressure threshold above a reduced hard WAL limit and exercise native commit/spill refusal, rollback preservation and resumption after a reader gap. They also exercise rollback journals, shared memory, competing temporary handles, encrypted rekey and incremental page reclamation. The existing measurement helper records the pressure allowance alongside actual WAL/main/SHM lengths and logical budgets.

Storage tests use isolated factories with reduced budgets and pressure thresholds. Auxiliary-file tests use injected replacement/cleanup failures and seeded interrupted staging files, plus physical lock/concurrent-writer tests; they do not simulate a machine power loss or establish filesystem rename durability on every platform. Structural admission tests do not establish correctness for every signed churn/recovery interleaving; the existing authenticated synchronization, revocation, recovery, fork, cutoff and prerequisite suites remain part of release validation. The critical-ingress tests cover the initial control-write and post-application cleanup boundaries; the native VFS tests cover physical refusal separately. The rotating diagnostic writer is tested directly in Debug and Release, while its production call sites remain Debug-only.

Schema migration tests use small encrypted vaults and controlled free-space probes. They verify that insufficient workspace leaves the original schema and key usable and that a recorded promotion can resume after interruption. The copy tests use bounded streams for cancellation and length-change boundaries.

## Evidence compaction and pending causal evidence

The `EvidenceCompaction` category extends the existing signed revocation scenarios with duplicate-proof reclamation, exact receipt/custody preservation, completed and pending delivery, missing/mismatching proof, reset/conflict retention, changed captures, failed-write accounting rollback, concurrent captures and reduced-capacity admission. Keyset tests put blocked or oversized records before independently reclaimable history. Analyzer tests cover all sixteen evidence tables, immutable composite receipt cursors, dependency references, scope validation and read-only behavior. Maintenance tests verify post-commit proof generations, rollback, coalescing, continuation, failed/exhausted-generation suppression and timestamp-only duplicate stability.

Recovered-origin fault cases verify UTF-8 accounting, exact retention of non-diagnostic evidence, replay/fork rejection, unavailable/unauthorized replacement proof, stored-only knowledge, journals, active conflicts, replacement histories, cutoff enforcement, write failure and revalidation. The opt-in churn case repeatedly restores an old duplicate revocation representation and verifies stable row/charge totals after cleanup; necessary historical operation/fault identities do not disappear.

The `CausalGC` category reuses encrypted bundles, signed envelopes and historical author verification in fast fixtures and a production-composition SQLite fixture. Two distinct deletion anchors verify partial collection against an old-key pending revision whose logical contents were incorporated indirectly. Missing anchor/merged proof, changed exact hashes, row/signature tampering, recovery candidates, isolated corruption and terminal forks retain deletions.

Production-SQLite cases cover checkpoint validity, independent-session reopen, complete backend restart, cancellation after canonical/publication flush, injected write/capacity failure with full accounting rollback, and canonical reconstruction after diagnostic compaction. A publication gate and an entry observer around the unmodified production lifecycle coordinator create controlled overlap with incoming snapshots, evidence compaction, signed account deletion, key replacement, device removal and canonical recovery. The observer preserves real locking, reentrancy and ingress fencing; it does not substitute fake authority. These cases cover the collector winning the publication boundary and the competing operation following it. Existing authority-first blockers, anti-entropy, relay, removal, recovery and opt-in multi-device suites remain part of release validation; arbitrary interleavings and physical-device behavior require broader validation.

```powershell
dotnet test .\Common\Tests\PasswordManagerLocal.Common.Tests.csproj -c Debug --no-build --no-restore --filter 'TestCategory=EvidenceCompaction&TestCategory!=SyncStressExtended'
dotnet test .\Common\Tests\PasswordManagerLocal.Common.Tests.csproj -c Debug --no-build --no-restore --filter 'TestCategory=CausalGC|FullyQualifiedName~UserTombstoneGarbageCollectorTests|FullyQualifiedName~UserTombstoneGarbageCollectorIntegrationTests|FullyQualifiedName~TombstonePendingEvidenceTests|FullyQualifiedName~TombstoneCollectionPersistenceTests'
dotnet test .\Common\Tests\PasswordManagerLocal.Common.Tests.csproj -c Debug --no-build --no-restore --environment 'PASSWORDMANAGERLOCAL_SYNC_STRESS=1' --filter 'TestCategory=EvidenceCompaction&TestCategory=SyncStressExtended'
```

## Physical-device coverage

In-process transport and controlled runtime services do not reproduce OS socket timing, Wi-Fi multicast, platform scheduling, force-stop, or installer behavior.

| Platform | Physical checks |
| --- | --- |
| Windows | Sign-in startup; frontend closure/reopen with one Agent; enabled idle; last-peer disable/re-enable/block/unblock; offline peer return; sleep/resume; interface/firewall changes; Agent restart; upgrade; revocation-only delivery; final receipt with another eligible profile; retry/restart status |
| Android | Foreground notification/readiness; activity closure/replacement; enabled idle and local reactivation; screen lock/sleep; Wi-Fi/router multicast; reboot/first unlock; supported service restoration; notification/start restrictions; battery/OEM limits; revocation-only delivery; remembered-key recovery; force-stop behavior |

Passing the seeded cases establishes behavior for those scenarios. It does not establish universal convergence across every interleaving or guarantee platform restoration when the operating system forbids execution.

## Platform verification

The CI workflow runs `Common.Tests` in Release on Ubuntu. The hosted network refresh cases in `SyncNetworkRefreshExecutionProfileTests` require access to network-interface enumeration. Run the Windows IPC and Endpoint RPC suites on Windows using the commands under [Supporting regression suites](#supporting-regression-suites).

The manually dispatched **Android package check** workflow builds the ARM64 Debug APK and runs `VerifyAndroidPackage.ps1` on the generated package. It uses debug signing and exercises package structure independently of release credentials. Device launch and Android lifecycle diagnostics can be checked on a supported test device or emulator with `Tools/Android/InvokeAndroidIntegrationChecks.ps1`. Pass the generated APK, the application ID, the launcher activity from the packaged manifest, and the intended test-device serial.

### Storage release checks

1. [Build the solution and run its tests](../INDEX.md#build-and-test). Run the [bounded-growth and capacity tests](#storage-capacity-tests) and [opt-in synchronization scenarios](#opt-in-scenarios) for storage or recovery changes.
2. Publish the Windows Native AOT and Android Release builds. On each platform, launch the release build with an encrypted test vault and verify that it reopens after a restart. Exercise the schema upgrade with a copy of an earlier vault in its original test installation, using the existing protected key.
3. Exercise ordinary device synchronization. Hold a reader snapshot until WAL pressure refuses a write, release the reader, and verify that the retry succeeds and the preceding committed data remains readable.
