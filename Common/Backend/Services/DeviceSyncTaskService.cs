using Microsoft.Extensions.DependencyInjection;
using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Constants;
using PasswordManagerLocal.Common.Backend.Sync;
using System.Collections.Concurrent;
using PasswordManagerLocal.Common.Backend.Sync.Discovery;

using PasswordManagerLocal.Common.Backend.Utils;
using PasswordManagerLocal.Common.Backend.Abstractions.Sync.Discovery;

using PasswordManagerLocal.Common.Backend.Internal.Sync;

using PasswordManagerLocal.Common.Backend.Diagnostics;
using System.Net;
using System.Net.Sockets;
namespace PasswordManagerLocal.Common.Backend.Services;

public sealed class DeviceSyncTaskService : IDeviceSyncTaskService, IDisposable
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ISyncTransportClientService _syncTransport;
    private readonly ISyncDeviceIdentityService _syncDeviceIdentities;
    private readonly IDiscoveredDeviceEndpointRegistry _endpointRegistry;
    private readonly IDeviceIdentityService _identity;
    private readonly IBackendExecutionProfileProvider? _executionProfile;
    private readonly TimeProvider _clock;
    private readonly IRevocationDeliveryActivity? _deliveryActivity;
    // A successful full reconciliation allows a short, bounded discovery-only quiet period.
    // This is process-local: agent restarts and network-service restarts always recheck peers.
    private static readonly TimeSpan InteractiveReconciliationInterval = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan BackgroundReconciliationInterval = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan VersionMismatchRetryInterval = TimeSpan.FromSeconds(30);
    private readonly Dictionary<Guid, SuccessfulReconciliation> _lastSuccessfulReconciliations = new();
    private readonly Dictionary<Guid, VersionMismatchRetry> _versionMismatchRetries = new();
    private readonly Dictionary<Guid, DiscoveredDeviceEndpoint> _runningEndpoints = new();
    private readonly ConcurrentDictionary<Guid, byte> _runningDeviceIds = new();
    private readonly ConcurrentDictionary<Guid, Task> _runningTasks = new();
    private readonly Dictionary<Guid, PendingDeviceSyncStart> _pendingStarts = new();
    private readonly Dictionary<Guid, TaskCompletionSource<bool>> _idleSignals = new();
    private readonly SemaphoreSlim _stopLock = new(1, 1);
    private readonly object _runtimeLock = new();
    private CancellationTokenSource _runtimeCancellation = new();

    public DeviceSyncTaskService(
        IServiceScopeFactory scopeFactory,
        ISyncTransportClientService syncTransport,
        ISyncDeviceIdentityService syncDeviceIdentities,
        IDiscoveredDeviceEndpointRegistry endpointRegistry,
        IDeviceIdentityService identity,
        IBackendExecutionProfileProvider? executionProfile = null,
        TimeProvider? clock = null,
        IRevocationDeliveryActivity? deliveryActivity = null)
    {
        _deliveryActivity = deliveryActivity;
        _executionProfile = executionProfile;
        _clock = clock ?? TimeProvider.System;
        _scopeFactory = scopeFactory;
        _syncTransport = syncTransport;
        _syncDeviceIdentities = syncDeviceIdentities;
        _endpointRegistry = endpointRegistry;
        _identity = identity;
    }


    public bool TryStart(DiscoveredDeviceEndpoint endpoint, Device device) =>
        TryStartCore(endpoint, device, discoveryOnly: false);

    public bool TryStartFromDiscovery(DiscoveredDeviceEndpoint endpoint, Device device) =>
        TryStartCore(endpoint, device, discoveryOnly: true);

    private bool TryStartCore(DiscoveredDeviceEndpoint endpoint, Device device, bool discoveryOnly)
    {
        if (!_identity.IsSyncOn)
            return false;

        if (device.Id == Guid.Empty)
            return false;

        if (!device.IsTrusted || device.IsBlocked)
            return false;

        if (IsLocalDevice(device))
            return false;

        if (string.IsNullOrWhiteSpace(endpoint.Host))
            return false;

        if (endpoint.Port <= 0)
            return false;

        if (string.IsNullOrWhiteSpace(endpoint.TlsCertFingerprint))
            return false;

        Device targetDevice;
        CancellationToken token;
        CancellationTokenSource runtime;
        lock (_runtimeLock)
        {
            if (!_identity.IsSyncOn || _runtimeCancellation.IsCancellationRequested)
                return false;

            if (_versionMismatchRetries.TryGetValue(device.Id, out var retry))
            {
                var elapsed = _clock.GetUtcNow() - retry.ObservedAt;
                if (elapsed >= TimeSpan.Zero && elapsed < VersionMismatchRetryInterval &&
                    SameEndpoint(retry.Endpoint, endpoint))
                    return false;

                _versionMismatchRetries.Remove(device.Id);
            }

            if (_runningDeviceIds.ContainsKey(device.Id))
            {
                // Frequent discovery packets must not generate an endless chain of
                // full sessions while an unchanged peer is already being synchronized.
                // An explicit activation still requests an immediate follow-up run.
                if (discoveryOnly && _runningEndpoints.TryGetValue(device.Id, out var current) &&
                    SameEndpoint(current, endpoint))
                    return false;

                if (!discoveryOnly || !_pendingStarts.TryGetValue(device.Id, out var existing) || existing.DiscoveryOnly)
                    _pendingStarts[device.Id] = new PendingDeviceSyncStart(CloneEndpoint(endpoint), CloneDevice(device), discoveryOnly);
                else
                    _pendingStarts[device.Id] = new PendingDeviceSyncStart(CloneEndpoint(endpoint), CloneDevice(device));
                return false;
            }

            _runningDeviceIds[device.Id] = 0;
            _runningEndpoints[device.Id] = CloneEndpoint(endpoint);
            if (!_idleSignals.ContainsKey(device.Id))
            {
                _idleSignals[device.Id] = new TaskCompletionSource<bool>(
                    TaskCreationOptions.RunContinuationsAsynchronously);
            }

            runtime = _runtimeCancellation;
            token = runtime.Token;
            targetDevice = CloneDevice(device);
            var task = PasswordManagerLocal.Common.Backend.Utils.IndependentBackgroundWork.Run(() => RunAsync(CloneEndpoint(endpoint), targetDevice, discoveryOnly, token, runtime), CancellationToken.None);
            _runningTasks[device.Id] = task;
        }

        return true;
    }


    public Task WaitForIdleAsync(Guid deviceId, CancellationToken ct = default)
    {
        if (deviceId == Guid.Empty)
            return Task.CompletedTask;

        Task idleTask;
        lock (_runtimeLock)
        {
            if (!_idleSignals.TryGetValue(deviceId, out var signal))
                return Task.CompletedTask;

            idleTask = signal.Task;
        }

        return ct.CanBeCanceled
            ? idleTask.WaitAsync(ct)
            : idleTask;
    }


    public async Task StopAllAsync(CancellationToken ct = default)
    {
        await _stopLock.WaitAsync(ct);
        try
        {
            Task[] runningTasks;

            lock (_runtimeLock)
            {
                _runtimeCancellation.Cancel();
                runningTasks = _runningTasks.Values.ToArray();
            }

            // A timeout is an unsafe stop, never permission to forget still-running workers.
            // Keep the old canceled generation and all ownership records until every task exits.
            await Task.WhenAll(runningTasks).WaitAsync(TimeSpan.FromSeconds(5), ct);

            TaskCompletionSource<bool>[] idleSignals;
            lock (_runtimeLock)
            {
                _runningDeviceIds.Clear();
                _runningEndpoints.Clear();
                _lastSuccessfulReconciliations.Clear();
                _versionMismatchRetries.Clear();
                _runningTasks.Clear();
                _pendingStarts.Clear();
                idleSignals = _idleSignals.Values.ToArray();
                _idleSignals.Clear();
                _runtimeCancellation.Dispose();
                _runtimeCancellation = new CancellationTokenSource();
            }

            foreach (var signal in idleSignals)
                signal.TrySetResult(true);
        }
        finally { _stopLock.Release(); }
    }

    public void Dispose()
    {
        TaskCompletionSource<bool>[] idleSignals;
        lock (_runtimeLock)
        {
            _runtimeCancellation.Cancel();
            _lastSuccessfulReconciliations.Clear();
            _versionMismatchRetries.Clear();
            _runningEndpoints.Clear();
            _pendingStarts.Clear();
            idleSignals = _idleSignals.Values.ToArray();
            _idleSignals.Clear();
            _runtimeCancellation.Dispose();
        }

        foreach (var signal in idleSignals)
            signal.TrySetResult(true);
    }


    private async Task RunAsync(DiscoveredDeviceEndpoint endpoint, Device targetDevice, bool discoveryOnly, CancellationToken ct, CancellationTokenSource runtime)
    {
        using var deliveryLease = _deliveryActivity?.Enter();
        var evidenceVersion = _deliveryActivity?.EvidenceVersion ?? 0;
        var completedFullReconciliation = false;
        var attemptedFullReconciliation = false;
        var versionMismatch = false;
        BackendDebugLog.Info(
            $"Outgoing synchronization worker started. TargetDeviceId={targetDevice.Id:N}, Endpoint={endpoint.Host}:{endpoint.Port}.",
            "Synchronization");

        try
        {
            // Only periodic discovery can be deferred. A durable delta, a device
            // activation, or an explicit synchronization request bypasses the window.
            // Check the persisted queue as well as the in-memory success stamp: missed
            // activation notifications must not postpone already durable work.
            if (discoveryOnly && RecentlyReconciled(endpoint, targetDevice.Id) &&
                !await HasQueuedAsync(targetDevice.Id, ct))
                return;

            attemptedFullReconciliation = true;
            // Authoritative epoch/membership barriers must arrive before ordinary snapshots that
            // depend on them. This avoids deleting a queue item after a receiver correctly rejects
            // a newer-epoch ordinary snapshot.
            if (!ct.IsCancellationRequested && _identity.IsSyncOn &&
                !await TryRunControlOperationAntiEntropyAsync(endpoint, targetDevice, ct))
            {
                return;
            }

            using (var routeScope = _scopeFactory.CreateScope())
            {
                var routes = routeScope.ServiceProvider.GetService<ISyncRouteRepository>();
                if (routes is not null && !await routes.HasEligibleUserForDeviceAsync(targetDevice.Id, ct))
                {
                    completedFullReconciliation = true;
                    return; // A control-only session must not fall through to ordinary encrypted data exchange.
                }
            }

            while (!ct.IsCancellationRequested && _identity.IsSyncOn &&
                   await TrySendNextAsync(endpoint, targetDevice, ct))
            {
            }

            // A false send result can mean that transport or target validation failed, not only
            // that the queue is empty. If ordinary durable work remains, stop this worker session
            // and let discovery/a later kick retry it. Continuing into anti-entropy and the final
            // drain used to send the same failed batch again immediately. Outstanding revocation
            // evidence is tracked separately: an offline recipient must not prevent an authorized
            // ordinary route from finishing its snapshot exchange and recording a quiet period.
            if (!ct.IsCancellationRequested && _identity.IsSyncOn &&
                await HasQueuedAsync(targetDevice.Id, ct))
            {
                return;
            }

            if (!ct.IsCancellationRequested && _identity.IsSyncOn &&
                !await TryRunAntiEntropyAsync(endpoint, targetDevice, ct))
            {
                return;
            }

            // A successful immediate merge can publish a fresh local origin revision and enqueue
            // ordinary outgoing work. Drain that work before ending this target-device session.
            while (!ct.IsCancellationRequested && _identity.IsSyncOn &&
                   await TrySendNextAsync(endpoint, targetDevice, ct))
            {
            }

            completedFullReconciliation = !ct.IsCancellationRequested && _identity.IsSyncOn;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (PeerSyncVersionMismatchException)
        {
            versionMismatch = true;
        }
        catch (Exception ex)
        {
            BackendDebugLog.Error($"Outgoing synchronization worker for device {targetDevice.Id:N} failed: {ex.Message}", ex);
        }
        finally
        {
            // Keep this device marked as running until the final persisted-work check
            // and reconciliation stamp are complete. Releasing that slot earlier lets
            // a discovery notification start an unnecessary second full session in
            // the window between completing the transport and recording its success.
            var hasPending = true;
            var pendingCheckSucceeded = false;
            var hasQueued = true;
            try
            {
                hasQueued = await HasQueuedAsync(targetDevice.Id, CancellationToken.None);
                hasPending = hasQueued || await HasPendingRevocationAsync(targetDevice.Id, CancellationToken.None);
                pendingCheckSucceeded = true;
            }
            catch (Exception ex)
            {
                // An unknown queue state must never create a discovery quiet period.
                BackendDebugLog.Error($"Outgoing synchronization worker final pending-work check for device {targetDevice.Id:N} failed: {ex.Message}", ex);
            }

            PendingDeviceSyncStart? pendingStart = null;
            bool ownsRunningSlot;
            lock (_runtimeLock)
            {
                // Keep generation ownership explicit. A canceled/retired worker must
                // never clear another generation's slot, request or reconciliation stamp.
                ownsRunningSlot = ReferenceEquals(runtime, _runtimeCancellation) &&
                                  _runningDeviceIds.ContainsKey(targetDevice.Id);
                if (ownsRunningSlot)
                {
                    if (versionMismatch && !ct.IsCancellationRequested)
                    {
                        var now = _clock.GetUtcNow();
                        foreach (var expired in _versionMismatchRetries
                            .Where(pair => now < pair.Value.ObservedAt ||
                                now - pair.Value.ObservedAt >= VersionMismatchRetryInterval)
                            .Select(pair => pair.Key).ToArray())
                            _versionMismatchRetries.Remove(expired);
                        _versionMismatchRetries[targetDevice.Id] = new VersionMismatchRetry(CloneEndpoint(endpoint), now);
                    }

                    if (attemptedFullReconciliation)
                    {
                        if (completedFullReconciliation && pendingCheckSucceeded && !hasQueued &&
                            evidenceVersion == (_deliveryActivity?.EvidenceVersion ?? 0) &&
                            !ct.IsCancellationRequested && _identity.IsSyncOn &&
                            !_runtimeCancellation.IsCancellationRequested)
                        {
                            _lastSuccessfulReconciliations[targetDevice.Id] =
                                new SuccessfulReconciliation(CloneEndpoint(endpoint), _clock.GetUtcNow(), evidenceVersion);
                        }
                        else
                        {
                            // Failed sessions must remain eligible for discovery retries.
                            _lastSuccessfulReconciliations.Remove(targetDevice.Id);
                        }
                    }

                    _runningDeviceIds.TryRemove(targetDevice.Id, out _);
                    _runningEndpoints.Remove(targetDevice.Id);
                    _runningTasks.TryRemove(targetDevice.Id, out _);
                    _pendingStarts.Remove(targetDevice.Id, out pendingStart);
                }
            }

            try
            {
                if (ownsRunningSlot)
                {
                    // Explicit activations and changed endpoints still request another
                    // session even if ordinary queue work is empty. A duplicate
                    // discovery of the same in-flight endpoint is never queued.
                    var rerunRequested = pendingStart is not null && _identity.IsSyncOn;
                    if (rerunRequested)
                    {
                        if (pendingStart!.DiscoveryOnly)
                            TryStartFromDiscovery(pendingStart.Endpoint, pendingStart.Device);
                        else
                            TryStart(pendingStart!.Endpoint, pendingStart.Device);
                    }
                    else if (pendingCheckSucceeded && !hasPending)
                    {
                        // Do not remove a peer's identity after its replacement worker
                        // has started while this cleanup was completing.
                        lock (_runtimeLock)
                        {
                            if (!_runningDeviceIds.ContainsKey(targetDevice.Id) &&
                                !_pendingStarts.ContainsKey(targetDevice.Id))
                            {
                                _syncDeviceIdentities.TryRemove(targetDevice);
                            }
                        }
                    }

                    BackendDebugLog.Info(
                        $"Outgoing synchronization worker session finished. TargetDeviceId={targetDevice.Id:N}, " +
                        $"PendingWork={hasPending}, RerunRequested={rerunRequested}.",
                        "Synchronization");
                }
            }
            catch (Exception ex)
            {
                BackendDebugLog.Error($"Outgoing synchronization worker cleanup for device {targetDevice.Id:N} failed: {ex.Message}", ex);
            }
            finally
            {
                TaskCompletionSource<bool>? idleSignal = null;
                if (ownsRunningSlot)
                {
                    lock (_runtimeLock)
                    {
                        // Keep the same signal until a remembered kick and any
                        // replacement session have completely finished.
                        if (!_runningDeviceIds.ContainsKey(targetDevice.Id) &&
                            !_pendingStarts.ContainsKey(targetDevice.Id) &&
                            _idleSignals.Remove(targetDevice.Id, out var signal))
                        {
                            idleSignal = signal;
                        }
                    }
                }

                idleSignal?.TrySetResult(true);
            }
        }
    }
    private async Task<bool> TrySendNextAsync(DiscoveredDeviceEndpoint endpoint, Device targetDevice, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();

        var queue = scope.ServiceProvider.GetRequiredService<ISyncQueueRepository>();
        var deltaBuilder = scope.ServiceProvider.GetRequiredService<IOutgoingDeltaBuilderService>();
        var authorization = scope.ServiceProvider.GetRequiredService<ISyncAuthorizationService>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        if (!_identity.IsSyncOn)
            return false;

        var queueItems = await queue.GetNextPendingBatchForDeviceAsync(targetDevice.Id, SyncConstants.PendingDeviceDeltaBatchSize, ct);
        if (queueItems.Count == 0)
            return false;

        var validItems = new List<(SyncQueueItem QueueItem, SyncItem SyncItem)>();
        foreach (var queueItem in queueItems)
        {
            if (queueItem.SyncItem is null || !await authorization.CanSendAsync(queueItem.SyncItem, targetDevice.Id, ct))
            {
                await queue.TryAcknowledgeAsync(queueItem.Id, queueItem.EnqueuedAt, ct);
                continue;
            }

            validItems.Add((queueItem, queueItem.SyncItem));
        }

        if (validItems.Count == 0)
        {
            await uow.SaveChangesAsync(ct);
            return true;
        }

        if (!await RefreshAndValidateTargetDeviceAsync(scope.ServiceProvider, targetDevice, endpoint, ct))
            return false;

        var sendItems = new List<(SyncQueueItem QueueItem, SyncItem SyncItem, DateTimeOffset EnqueuedAt, NetworkDelta Delta)>();
        long totalPayloadBytes = 0;
        foreach (var item in validItems)
        {
            try
            {
                var delta = await deltaBuilder.BuildAsync(item.SyncItem, targetDevice, ct);
                if (totalPayloadBytes + delta.Payload.Length > SyncConstants.MaxIncomingDeltaTotalBytesPerCall)
                    break;

                totalPayloadBytes += delta.Payload.Length;
                sendItems.Add((item.QueueItem, item.SyncItem, item.QueueItem.EnqueuedAt, delta));
            }
            catch (InvalidOperationException ex)
            {
                BackendDebugLog.Error(
                    $"Discarding invalid outgoing sync item {item.SyncItem.Id:N} ({item.SyncItem.ModelType}/{item.SyncItem.ChangeType}) for device {targetDevice.Id:N}: {ex.Message}",
                    ex);
                await queue.TryAcknowledgeAsync(item.QueueItem.Id, item.QueueItem.EnqueuedAt, ct);
            }
            catch (InvalidDataException ex)
            {
                BackendDebugLog.Error(
                    $"Discarding malformed outgoing sync item {item.SyncItem.Id:N} ({item.SyncItem.ModelType}/{item.SyncItem.ChangeType}) for device {targetDevice.Id:N}: {ex.Message}",
                    ex);
                await queue.TryAcknowledgeAsync(item.QueueItem.Id, item.QueueItem.EnqueuedAt, ct);
            }
        }

        if (sendItems.Count == 0)
        {
            await uow.SaveChangesAsync(ct);
            return true;
        }

        if (!_identity.IsSyncOn)
            return false;

        for (var i = sendItems.Count - 1; i >= 0; i--)
        {
            var item = sendItems[i];
            if (await authorization.CanSendAsync(item.SyncItem, targetDevice.Id, ct))
                continue;

            await queue.TryAcknowledgeAsync(item.QueueItem.Id, item.EnqueuedAt, ct);
            sendItems.RemoveAt(i);
        }

        if (sendItems.Count == 0)
        {
            await uow.SaveChangesAsync(ct);
            return true;
        }

        var sent = await _syncTransport.SendDeltasAsync(
            endpoint.Host,
            endpoint.Port,
            targetDevice.TlsCertFingerprint,
            sendItems.Select(x => x.Delta).ToArray(),
            ct);

        if (!sent)
        {
            // A false result also covers a non-durable receipt or temporary remote
            // state failure. It does not prove the learned address is invalid.
            // Keep its existing freshness/expiry so later activation can retry;
            // do not erase a route refreshed by discovery while this send ran.
            return false;
        }

        var acknowledgedCount = 0;
        foreach (var item in sendItems)
        {
            if (await queue.TryAcknowledgeAsync(item.QueueItem.Id, item.EnqueuedAt, ct))
                acknowledgedCount++;
        }

        await uow.SaveChangesAsync(ct);

        foreach (var item in sendItems)
            await CleanupDetachedDeviceIfSyncCompletedAsync(scope.ServiceProvider, item.SyncItem, targetDevice.Id, ct);

        BackendDebugLog.Info(
            $"Outgoing synchronization delta batch completed successfully. TargetDeviceId={targetDevice.Id:N}, " +
            $"DeltaCount={sendItems.Count}, AcknowledgedCount={acknowledgedCount}, PayloadBytes={totalPayloadBytes}.",
            "Synchronization");

        return true;
    }


    private async Task<bool> TryRunControlOperationAntiEntropyAsync(
        DiscoveredDeviceEndpoint endpoint,
        Device targetDevice,
        CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var antiEntropy = scope.ServiceProvider.GetService<IUserControlOperationAntiEntropyService>();
        if (antiEntropy is null)
            return true;

        if (!await RefreshAndValidateTargetDeviceAsync(scope.ServiceProvider, targetDevice, endpoint, ct))
            return false;

        var localInventory = await antiEntropy.BuildInventoryAsync(targetDevice.Id, ct);
        var exchange = await _syncTransport.ExchangeUserControlOperationInventoryAsync(
            endpoint.Host,
            endpoint.Port,
            targetDevice.TlsCertFingerprint,
            localInventory,
            ct);

        await antiEntropy.AcceptReceiptReplyAsync(targetDevice.Id, localInventory, exchange, ct);

        if (exchange.RequestedOperations.Count > 0)
        {
            var requestedDeltas = await antiEntropy.BuildRequestedOperationDeltasAsync(
                targetDevice.Id,
                exchange.RequestedOperations,
                ct);
            if (requestedDeltas.Count != exchange.RequestedOperations.Count)
                throw new InvalidDataException("Not every requested control operation could be relayed exactly.");

            if (!await _syncTransport.SendDeltasAsync(
                    endpoint.Host,
                    endpoint.Port,
                    targetDevice.TlsCertFingerprint,
                    requestedDeltas,
                    ct))
            {
                return false;
            }
        }

        var missing = antiEntropy.FindMissingOperations(localInventory, exchange.Users);
        // A removed installation may advertise operations it created after the signed
        // cutoff. Never request user control traffic from it (or, on the removed
        // installation, from another peer) after delivering the revocation.
        var operations = scope.ServiceProvider.GetRequiredService<IUserControlOperationRepository>();
        var revokedHere = new HashSet<Guid>();
        foreach (var operation in await operations.ListAllRelayableAsync(ct))
        {
            if (operation.OperationType != UserControlOperationType.DeviceRemoval ||
                operation.Status != UserControlOperationStatus.Applied)
                continue;
            var envelope = UserControlOperationEnvelopeUtil.Deserialize(operation.EnvelopePayload);
            var removal = UserControlOperationEnvelopeUtil.DeserializeDeviceRemovalPayload(envelope.OperationPayload);
            if (removal.RemovedDeviceId == targetDevice.Id || removal.RemovedDeviceId == _identity.LocalDeviceId)
                revokedHere.Add(operation.UserId);
        }
        // Historical peer authentication permits the missing signed predecessor chain even
        // when ordinary profile sync is off. Never accept post-cutoff control from a removed peer.
        missing = missing.Where(request => !revokedHere.Contains(Guid.Parse(request.UserId)) ||
            request.OperationType == (int)UserControlOperationType.AccountDeletion).ToList();
        if (missing.Count == 0)
            return await ExchangeRevocationReceiptsAsync(antiEntropy, endpoint, targetDevice, exchange, ct, exchange.RequestedOperations.Count > 0);

        var requestBatch = new UserControlOperationRequestBatch();
        requestBatch.Requests.AddRange(missing);
        var receivedDeltas = await _syncTransport.RequestUserControlOperationsAsync(
            endpoint.Host,
            endpoint.Port,
            targetDevice.TlsCertFingerprint,
            requestBatch,
            ct);
        if (receivedDeltas.Count == 0)
            return false;

        var expected = missing.ToDictionary(
            request => ParseControlRequestKey(request),
            request => request.ExpectedOperationHash.ToByteArray());
        var fulfilled = new HashSet<Guid>();
        var applier = scope.ServiceProvider.GetRequiredService<IIncomingDeltaApplierService>();
        foreach (var delta in receivedDeltas.OrderBy(delta => delta.Ts))
        {
            var result = await applier.ApplyAsync(delta, ct);
            var receipt = result.UserControlOperationReceipt
                ?? throw new InvalidDataException("A relayed control operation did not produce an explicit receipt.");
            if (!expected.TryGetValue(receipt.OperationId, out var expectedHash) ||
                !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(expectedHash, receipt.OperationHash))
            {
                throw new InvalidDataException("A relayed control operation did not match an exact outstanding request.");
            }
            if (!IsDurableControlOperationReceipt(receipt.State))
                throw new InvalidDataException($"A relayed control operation was not durably accepted: {receipt.State}.");
            if (!fulfilled.Add(receipt.OperationId))
                throw new InvalidDataException("The relay returned the same requested control operation more than once.");
        }

        if (fulfilled.Count != expected.Count) return false;
        return await ExchangeRevocationReceiptsAsync(antiEntropy, endpoint, targetDevice, exchange, ct, refreshInventory: true);
    }

    private async Task<bool> ExchangeRevocationReceiptsAsync(IUserControlOperationAntiEntropyService antiEntropy,
        DiscoveredDeviceEndpoint endpoint, Device targetDevice, UserControlOperationInventoryExchangeReply reply,
        CancellationToken ct, bool refreshInventory)
    {
        // Bounded reciprocal inventory rounds send only requested signed evidence. More work
        // remains restart-safe in SQLite and is discovered by the next ordinary reconciliation.
        for (var round = 0; round < 6; round++)
        {
            var request = await antiEntropy.BuildReceiptFollowUpAsync(targetDevice.Id, reply, ct);
            if (request is null && round == 0 && refreshInventory)
                request = await antiEntropy.BuildInventoryAsync(targetDevice.Id, ct);
            if (request is null) return true;
            reply = await _syncTransport.ExchangeUserControlOperationInventoryAsync(
                endpoint.Host, endpoint.Port, targetDevice.TlsCertFingerprint, request, ct);
            await antiEntropy.AcceptReceiptReplyAsync(targetDevice.Id, request, reply, ct);
        }
        return true;
    }

    private Guid ParseControlRequestKey(UserControlOperationRequest request)
    {
        if (!Guid.TryParse(request.OperationId, out var operationId) || operationId == Guid.Empty)
            throw new InvalidDataException("The control-operation request identity is invalid.");
        return operationId;
    }

    private bool IsDurableControlOperationReceipt(UserControlOperationReceiptState state) =>
        state is UserControlOperationReceiptState.StoredPending or
            UserControlOperationReceiptState.AlreadyStored or
            UserControlOperationReceiptState.Applied or
            UserControlOperationReceiptState.Obsolete;


    private async Task<bool> TryRunAntiEntropyAsync(DiscoveredDeviceEndpoint endpoint, Device targetDevice, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try { return await RunAntiEntropyAttemptAsync(endpoint, targetDevice, ct); }
            catch (Exception ex) when (ex is PasswordManagerLocal.Common.Backend.Exceptions.SyncStateUnavailableException ||
                ex is PasswordManagerLocal.Common.Backend.Sync.Tcp.SyncProtocolException { StatusCode: PasswordManagerLocal.Common.Backend.Sync.Tcp.SyncProtocolStatusCode.Unavailable })
            {
                BackendDebugLog.Warning("Snapshot inventory changed; retrying without a peer penalty.", category: "Synchronization");
                if (attempt < 2) await Task.Delay(TimeSpan.FromMilliseconds(100 * (attempt + 1)), ct);
            }
        }
        return false; // Durable work remains pending for discovery/activation retry.
    }

    private async Task<bool> RunAntiEntropyAttemptAsync(
        DiscoveredDeviceEndpoint endpoint,
        Device targetDevice,
        CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var antiEntropy = scope.ServiceProvider.GetService<IUserSnapshotAntiEntropyService>();
        if (antiEntropy is null)
            return true;

        // The historical route is only for signed control operations. Snapshot
        // inventories require an active user route on both ends.
        var routes = scope.ServiceProvider.GetRequiredService<ISyncRouteRepository>();
        if (!await routes.HasEligibleUserForDeviceAsync(targetDevice.Id, ct))
            return true;

        if (!await RefreshAndValidateTargetDeviceAsync(scope.ServiceProvider, targetDevice, endpoint, ct))
            return false;

        var localInventory = await antiEntropy.BuildInventoryAsync(targetDevice.Id, ct);
        var exchange = await _syncTransport.ExchangeUserSnapshotInventoryAsync(
            endpoint.Host,
            endpoint.Port,
            targetDevice.TlsCertFingerprint,
            localInventory,
            ct);
        await AcceptAuthorizedEndpointHintsAsync(targetDevice.Id, exchange.EndpointHints, ct);

        if (exchange.RequestedSnapshots.Count > 0)
        {
            var requestedDeltas = await antiEntropy.BuildRequestedSnapshotDeltasAsync(
                targetDevice.Id,
                exchange.RequestedSnapshots,
                ct);
            if (requestedDeltas.Count != exchange.RequestedSnapshots.Count)
                throw new InvalidDataException("Not every requested user snapshot could be relayed exactly.");

            if (!await _syncTransport.SendDeltasAsync(
                    endpoint.Host,
                    endpoint.Port,
                    targetDevice.TlsCertFingerprint,
                    requestedDeltas,
                    ct))
            {
                return false;
            }
        }

        var missing = antiEntropy.FindMissingSnapshots(localInventory, exchange.Users, targetDevice.Id);
        if (missing.Count == 0)
            return true;

        var requestBatch = new UserSnapshotRequestBatch();
        requestBatch.Requests.AddRange(missing);
        var receivedDeltas = await _syncTransport.RequestUserSnapshotsAsync(
            endpoint.Host,
            endpoint.Port,
            targetDevice.TlsCertFingerprint,
            requestBatch,
            ct);
        if (receivedDeltas.Count == 0)
            return false;

        var expected = missing.ToDictionary(
            request => BuildSnapshotRequestKey(request),
            request => request.ExpectedSnapshotHash.ToByteArray());
        var fulfilled = new HashSet<(Guid UserId, Guid OriginDeviceId, Guid OriginInstanceId, long Revision)>();
        var applier = scope.ServiceProvider.GetRequiredService<IIncomingDeltaApplierService>();

        foreach (var delta in receivedDeltas.OrderBy(delta => delta.Ts))
        {
            var result = await applier.ApplyAsync(delta, ct);
            var receipt = result.UserSnapshotReceipt
                ?? throw new InvalidDataException("A relayed user snapshot did not produce an explicit receipt.");
            var key = (receipt.UserId, receipt.OriginDeviceId, receipt.OriginInstanceId, receipt.OriginRevision);
            if (!expected.TryGetValue(key, out var expectedHash) ||
                !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(expectedHash, receipt.SnapshotHash))
            {
                throw new InvalidDataException("A relayed user snapshot did not match an exact outstanding request.");
            }

            if (!IsDurableSnapshotReceipt(receipt.State))
                throw new InvalidDataException($"A relayed user snapshot was not durably accepted: {receipt.State}.");
            if (!fulfilled.Add(key))
                throw new InvalidDataException("The relay returned the same requested user snapshot more than once.");
        }

        if (fulfilled.Count != expected.Count)
            return false;

        // This reply may have introduced the device/link that made one of its
        // hints eligible. Re-check against freshly committed state after applying
        // snapshots, rather than discarding that hint until another discovery pass.
        await AcceptAuthorizedEndpointHintsAsync(targetDevice.Id, exchange.EndpointHints, ct);
        return true;
    }

    private async Task AcceptAuthorizedEndpointHintsAsync(
        Guid sourceDeviceId,
        IEnumerable<PeerEndpointHint> hints, CancellationToken ct)
    {
        var received = hints.Take(SyncConstants.MaxPeerEndpointHints + 1).ToArray();
        if (received.Length > SyncConstants.MaxPeerEndpointHints)
            throw new InvalidDataException("The peer supplied too many endpoint hints.");
        using var scope = _scopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var links = services.GetRequiredService<IUserDeviceRepository>();
        var localLinks = services.GetRequiredService<ILocalUserDeviceRepository>();
        var devices = services.GetRequiredService<IDeviceRepository>();
        var sourceLinks = await links.ListByDeviceAsync(sourceDeviceId, ct);
        var eligibleUsers = new HashSet<Guid>();
        foreach (var link in sourceLinks)
        {
            if (link.IsDeleted || !link.IsSyncOn || !await localLinks.IsSyncOnAsync(link.UserId, ct)) continue;
            try { link.VerifyIntegrity(); eligibleUsers.Add(link.UserId); }
            catch (Exception ex) when (ex is InvalidDataException or PasswordManagerLocal.Common.Contracts.Errors.InvalidDataIntegrityException) { }
        }
        var activated = new List<Device>();
        var seen = new HashSet<Guid>();
        foreach (var hint in received)
        {
            if (!Guid.TryParse(hint.DeviceId, out var id) || id == Guid.Empty ||
                id == sourceDeviceId || id == _identity.LocalDeviceId || !seen.Add(id) ||
                hint.Port is < 1 or > 65535 ||
                !IPAddress.TryParse(hint.Host, out var address) ||
                address.AddressFamily != AddressFamily.InterNetwork) continue;
            var bytes = address.GetAddressBytes();
            if (!(bytes[0] == 10 || bytes[0] == 127 ||
                bytes[0] == 172 && bytes[1] is >= 16 and <= 31 ||
                bytes[0] == 192 && bytes[1] == 168)) continue;
            var device = await devices.GetByIdAsNoTrackingAsync(id, ct);
            if (device is null || !device.IsTrusted || device.IsBlocked ||
                !string.Equals(FingerprintUtil.NormalizeOrEmpty(device.TlsCertFingerprint),
                    FingerprintUtil.NormalizeOrEmpty(hint.TlsCertFingerprint), StringComparison.OrdinalIgnoreCase)) continue;
            try { device.VerifyIntegrity(); }
            catch (Exception ex) when (ex is InvalidDataException or PasswordManagerLocal.Common.Contracts.Errors.InvalidDataIntegrityException) { continue; }
            var authorized = false;
            foreach (var userId in eligibleUsers)
            {
                var candidateLink = await links.GetAsync(userId, id, ct);
                if (candidateLink is null || candidateLink.IsDeleted || !candidateLink.IsSyncOn) continue;
                try { candidateLink.VerifyIntegrity(); authorized = true; break; }
                catch (Exception ex) when (ex is InvalidDataException or PasswordManagerLocal.Common.Contracts.Errors.InvalidDataIntegrityException) { }
            }
            if (!authorized) continue;
            var endpointChanged = !_endpointRegistry.TryGetByFingerprint(device.TlsCertFingerprint, out var previous) ||
                                  previous is null || previous.Port != hint.Port ||
                                  !string.Equals(previous.Host, hint.Host, StringComparison.OrdinalIgnoreCase);
            _endpointRegistry.AddOrUpdate(new DiscoveredDeviceEndpoint
            {
                Host = hint.Host, Port = hint.Port, TlsCertFingerprint = device.TlsCertFingerprint,
                ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(2)
            });
            // Repeated hints refresh freshness without making A -> B -> C gossip
            // continually restart idle workers. Pending delivery still needs a kick
            // if an earlier attempt through the same endpoint failed.
            if (endpointChanged || await HasPendingAsync(device.Id, ct))
                activated.Add(device);
        }
        if (activated.Count != 0)
            services.GetRequiredService<IPendingSyncActivationService>().ActivateDevices(activated);
    }


    private (Guid UserId, Guid OriginDeviceId, Guid OriginInstanceId, long Revision) BuildSnapshotRequestKey(
        UserSnapshotRequest request)
    {
        if (!Guid.TryParse(request.UserId, out var userId) ||
            !Guid.TryParse(request.OriginDeviceId, out var originDeviceId) ||
            !Guid.TryParse(request.OriginInstanceId, out var originInstanceId))
        {
            throw new InvalidDataException("The user snapshot request identity is invalid.");
        }

        return (userId, originDeviceId, originInstanceId, request.OriginRevision);
    }


    private bool IsDurableSnapshotReceipt(UserSnapshotReceiptState state) =>
        state is UserSnapshotReceiptState.StoredPending or
            UserSnapshotReceiptState.ReplacedOlderPending or
            UserSnapshotReceiptState.AlreadyStored or
            UserSnapshotReceiptState.StoredMergedReceipt or
            UserSnapshotReceiptState.MergedImmediately or
            UserSnapshotReceiptState.ObsoleteRevision or
            UserSnapshotReceiptState.RejectedAccountDeleted;


    private async Task<bool> RefreshAndValidateTargetDeviceAsync(IServiceProvider services, Device targetDevice, DiscoveredDeviceEndpoint endpoint, CancellationToken ct)
    {
        var devices = services.GetRequiredService<IDeviceRepository>();
        var freshDevice = await devices.GetByIdWithUserDevicesAsync(targetDevice.Id, ct);
        if (!_identity.IsSyncOn || freshDevice is null || !freshDevice.IsTrusted || freshDevice.IsBlocked || IsLocalDevice(freshDevice))
        {
            _syncDeviceIdentities.TryRemove(targetDevice);
            return false;
        }

        if (freshDevice.PublicKey.Length == 0 ||
            freshDevice.SignPublicKey.Length == 0 ||
            string.IsNullOrWhiteSpace(freshDevice.TlsCertFingerprint) ||
            !string.Equals(FingerprintUtil.NormalizeOrEmpty(freshDevice.TlsCertFingerprint), FingerprintUtil.NormalizeOrEmpty(endpoint.TlsCertFingerprint), StringComparison.OrdinalIgnoreCase))
        {
            _syncDeviceIdentities.TryRemove(freshDevice);
            return false;
        }


        targetDevice.PublicKey = freshDevice.PublicKey.ToArray();
        targetDevice.SignPublicKey = freshDevice.SignPublicKey.ToArray();
        targetDevice.TlsCertFingerprint = freshDevice.TlsCertFingerprint;
        targetDevice.LastKnownHash = freshDevice.LastKnownHash.ToArray();
        targetDevice.LastSync = UtcDateTimeUtil.ToUtc(freshDevice.LastSync);
        targetDevice.LastSeen = UtcDateTimeUtil.ToUtc(freshDevice.LastSeen);
        targetDevice.IsTrusted = freshDevice.IsTrusted;
        targetDevice.IsBlocked = freshDevice.IsBlocked;
        targetDevice.BlockedReason = freshDevice.BlockedReason;
        targetDevice.BlockedAt = UtcDateTimeUtil.ToUtc(freshDevice.BlockedAt);
        targetDevice.InvalidSyncAttemptCount = freshDevice.InvalidSyncAttemptCount;
        targetDevice.LastInvalidSyncAttemptAt = UtcDateTimeUtil.ToUtc(freshDevice.LastInvalidSyncAttemptAt);
        targetDevice.LastModifiedAt = UtcDateTimeUtil.ToUtc(freshDevice.LastModifiedAt);
        targetDevice.IntegrityHash = freshDevice.IntegrityHash.ToArray();

        return true;
    }


    private async Task CleanupDetachedDeviceIfSyncCompletedAsync(IServiceProvider services, SyncItem syncItem, Guid targetDeviceId, CancellationToken ct)
    {
        if (syncItem.ModelType != SyncModelType.UserDevice || syncItem.ChangeType != SyncChangeType.Deleted)
            return;

        var queue = services.GetRequiredService<ISyncQueueRepository>();
        if (await queue.HasPendingForSyncItemAsync(syncItem.Id, ct))
            return;

        var userDevices = services.GetRequiredService<IUserDeviceRepository>();
        var devices = services.GetRequiredService<IDeviceRepository>();
        var tombstones = services.GetRequiredService<ISyncTombstoneRepository>();
        var uow = services.GetRequiredService<IUnitOfWork>();

        var userDevice = await userDevices.GetByModelIdAsync(syncItem.ModelId, ct);
        if (userDevice is null || !userDevice.IsDeleted)
            return;

        await tombstones.UpsertAsync(syncItem.ModelId, SyncModelType.UserDevice, syncItem.ChangedAtTs, ct);

        if (!await userDevices.HasAnyActiveLinkForDeviceAsync(userDevice.DeviceId, ct))
        {
            var device = await devices.GetByIdWithUserDevicesAsync(userDevice.DeviceId, ct);
            if (device is not null)
            {
                _syncDeviceIdentities.TryRemove(device);
                devices.Delete(device);
            }
        }
        else
        {
            userDevices.Delete(userDevice);
        }

        await uow.SaveChangesAsync(ct);
    }


    private async Task<bool> HasQueuedAsync(Guid deviceId, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ISyncQueueRepository>().HasPendingForDeviceAsync(deviceId, ct);
    }

    private async Task<bool> HasPendingAsync(Guid deviceId, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var queue = scope.ServiceProvider.GetRequiredService<ISyncQueueRepository>();
        if (await queue.HasPendingForDeviceAsync(deviceId, ct))
            return true;

        var delivery = scope.ServiceProvider.GetService<IRevocationDeliveryService>();
        return delivery is not null && await delivery.HasPendingForPeerAsync(deviceId, ct);
    }

    private async Task<bool> HasPendingRevocationAsync(Guid deviceId, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var delivery = scope.ServiceProvider.GetService<IRevocationDeliveryService>();
        return delivery is not null && await delivery.HasPendingForPeerAsync(deviceId, ct);
    }

    private bool RecentlyReconciled(DiscoveredDeviceEndpoint endpoint, Guid deviceId)
    {
        lock (_runtimeLock)
        {
            if (!_lastSuccessfulReconciliations.TryGetValue(deviceId, out var previous) ||
                !SameEndpoint(previous.Endpoint, endpoint) || previous.EvidenceVersion != (_deliveryActivity?.EvidenceVersion ?? 0))
                return false;

            var age = _clock.GetUtcNow() - previous.FinishedAt;
            var interval = _executionProfile?.IsInteractive == true
                ? InteractiveReconciliationInterval
                : BackgroundReconciliationInterval;
            return age >= TimeSpan.Zero && age < interval;
        }
    }

    private static bool SameEndpoint(DiscoveredDeviceEndpoint a, DiscoveredDeviceEndpoint b) =>
        a.Port == b.Port &&
        string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(FingerprintUtil.NormalizeOrEmpty(a.TlsCertFingerprint),
            FingerprintUtil.NormalizeOrEmpty(b.TlsCertFingerprint), StringComparison.OrdinalIgnoreCase);

    private sealed record SuccessfulReconciliation(DiscoveredDeviceEndpoint Endpoint, DateTimeOffset FinishedAt, long EvidenceVersion);
    private sealed record VersionMismatchRetry(DiscoveredDeviceEndpoint Endpoint, DateTimeOffset ObservedAt);

    private bool IsLocalDevice(Device device)
    {
        if (!_identity.IsInitialized)
            return false;

        if (device.Id == _identity.LocalDeviceId)
            return true;

        if (device.SignPublicKey.SequenceEqual(_identity.SignPublicKey))
            return true;

        return string.Equals(FingerprintUtil.NormalizeOrEmpty(device.TlsCertFingerprint), FingerprintUtil.NormalizeOrEmpty(_identity.FingerprintHex), StringComparison.OrdinalIgnoreCase);
    }


    private Device CloneDevice(Device source) =>
        new()
        {
            Id = source.Id,
            PublicKey = source.PublicKey.ToArray(),
            SignPublicKey = source.SignPublicKey.ToArray(),
            TlsCertFingerprint = source.TlsCertFingerprint,
            DeviceType = source.DeviceType,
            LastKnownHash = source.LastKnownHash.ToArray(),
            LastSync = UtcDateTimeUtil.ToUtc(source.LastSync),
            LastSeen = UtcDateTimeUtil.ToUtc(source.LastSeen),
            IsTrusted = source.IsTrusted,
            IsBlocked = source.IsBlocked,
            BlockedReason = source.BlockedReason,
            BlockedAt = UtcDateTimeUtil.ToUtc(source.BlockedAt),
            InvalidSyncAttemptCount = source.InvalidSyncAttemptCount,
            LastInvalidSyncAttemptAt = UtcDateTimeUtil.ToUtc(source.LastInvalidSyncAttemptAt),
            IntegrityHash = source.IntegrityHash.ToArray(),
            LastModifiedAt = UtcDateTimeUtil.ToUtc(source.LastModifiedAt)
        };


    private DiscoveredDeviceEndpoint CloneEndpoint(DiscoveredDeviceEndpoint source) =>
        new()
        {
            Host = source.Host,
            Port = source.Port,
            TlsCertFingerprint = source.TlsCertFingerprint
        };


}
