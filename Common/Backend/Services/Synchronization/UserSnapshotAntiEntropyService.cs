using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using PasswordManagerLocal.Common.Backend.Exceptions;
using Google.Protobuf;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using PasswordManagerLocal.Common.Backend.Constants;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Sync.Tombstones;
using PasswordManagerLocal.Common.Backend.Utils;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Devices;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Recovery;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Sync.Snapshots;
using System.Security.Cryptography;
using System.Text.Json;
using PasswordManagerLocal.Common.Contracts.Exceptions;

namespace PasswordManagerLocal.Common.Backend.Services.Synchronization;

/// <summary>
/// Builds compact stored/merged inventories and serves exact immutable user snapshots.
/// Relay preserves immutable original-author envelopes. Transport eligibility remains current,
/// while original-author eligibility is verified against durable membership history and cutoffs.
/// </summary>
public sealed class UserSnapshotAntiEntropyService : IUserSnapshotAntiEntropyService
{
    private readonly IUserLifecycleCoordinator _lifecycle;
    private readonly IServiceScopeFactory? _scopes;
    private readonly IUserRepository _users;
    private readonly IUserDeviceRepository _userDevices;
    private readonly ILocalUserDeviceRepository _localUsers;
    private readonly IUserRevisionKnowledgeRepository _knowledge;
    private readonly IUserSyncSnapshotRepository _snapshots;
    private readonly IDeviceRepository _devices;
    private readonly IOutgoingDeltaBuilderService _deltaBuilder;
    private readonly IDeviceIdentityService _identity;
    private readonly IUserMembershipAuthorizationService _membershipAuthorization;
    private readonly IDeletedUserBarrierRepository? _deletionBarriers;
    private readonly IUserSyncKeyResolverService? _keyResolver;
    private readonly IUserDataBundleVerificationService? _bundleVerification;
    private readonly IMemoryCache? _equivalenceCache;
    private readonly ICriticalControlIngressStore? _criticalIngress;

    public UserSnapshotAntiEntropyService(
        IUserRepository users,
        IUserDeviceRepository userDevices,
        ILocalUserDeviceRepository localUsers,
        IUserRevisionKnowledgeRepository knowledge,
        IUserSyncSnapshotRepository snapshots,
        IDeviceRepository devices,
        IOutgoingDeltaBuilderService deltaBuilder,
        IDeviceIdentityService identity,
        IUserMembershipAuthorizationService membershipAuthorization,
        IDeletedUserBarrierRepository? deletionBarriers = null,
        IUserLifecycleCoordinator? lifecycle = null,
        IServiceScopeFactory? scopes = null,
        IUserSyncKeyResolverService? keyResolver = null,
        IUserDataBundleVerificationService? bundleVerification = null,
        IMemoryCache? equivalenceCache = null, ICriticalControlIngressStore? criticalIngress = null)
    {
        _lifecycle = lifecycle ?? new UserLifecycleCoordinatorService();
        _scopes = scopes;
        _users = users;
        _userDevices = userDevices;
        _localUsers = localUsers;
        _knowledge = knowledge;
        _snapshots = snapshots;
        _devices = devices;
        _deltaBuilder = deltaBuilder;
        _identity = identity;
        _membershipAuthorization = membershipAuthorization;
        _deletionBarriers = deletionBarriers;
        _keyResolver = keyResolver;
        _bundleVerification = bundleVerification;
        _equivalenceCache = equivalenceCache;
        _criticalIngress = criticalIngress;
    }




    public async Task<UserSnapshotInventoryExchangeRequest> BuildInventoryAsync(
        Guid peerDeviceId,
        CancellationToken ct = default)
    {
        if (_scopes is not null)
        {
            using var scope = _scopes.CreateScope();
            return await ((UserSnapshotAntiEntropyService)scope.ServiceProvider
                .GetRequiredService<IUserSnapshotAntiEntropyService>()).BuildInventoryCoreAsync(peerDeviceId, ct);
        }
        return await BuildInventoryCoreAsync(peerDeviceId, ct);
    }


    private async Task<UserSnapshotInventoryExchangeRequest> BuildInventoryCoreAsync(Guid peerDeviceId, CancellationToken ct)
    {
        var peer = await LoadAuthorizedPeerAsync(peerDeviceId, ct);
        var result = new UserSnapshotInventoryExchangeRequest();
        var eligibleUsers = await LoadEligibleUsersAsync(peerDeviceId, ct);

        var totalEntries = 0;
        foreach (var eligible in eligibleUsers.OrderBy(user => user.UId))
        {
            await _lifecycle.ExecuteAsync(eligible.UId, async ct =>
            {
            var user = await _users.GetDetachedByIdAsync(eligible.UId, ct);
            if (user is null) return;
            var userInventory = new UserSnapshotUserInventory
            {
                UserId = user.UId.ToString("N"),
                UserKeyEpoch = user.KeyEpoch,
                MembershipEpoch = user.MembershipEpoch
            };

            UserSnapshotInventoryMetadata? peerSnapshot = null;
            UserSnapshotInventoryMetadata? localPublication = null;
            UserSnapshotRevisionInventory? localPublicationInventory = null;
            var entries = await _knowledge.ListForInventoryAsync(user.UId, user.KeyEpoch, ct);
            foreach (var (item, retained) in entries
                         .OrderBy(entry => entry.Knowledge.OriginDeviceId)
                         .ThenBy(entry => entry.Knowledge.OriginInstanceId))
            {
                if (item.HighestStoredRevision < 0 || item.HighestMergedRevision < 0)
                    throw new SyncStateUnavailableException("User revision knowledge contains an invalid revision.");
                if (item.HighestStoredRevision > 0 &&
                    item.HighestStoredSnapshotHash.Length != SyncConstants.SyncDeltaPayloadHashBytes)
                {
                    throw new SyncStateUnavailableException("User revision knowledge is missing its known snapshot hash.");
                }
                if (item.HighestStoredRevision == 0 && item.HighestStoredSnapshotHash.Length != 0)
                    throw new SyncStateUnavailableException("User revision knowledge contains a hash without a known revision.");

                var storedRevision = 0L;
                byte[] storedHash = [];
                var quarantinedRevision = 0L;
                byte[] quarantinedHash = [];
                byte[] conflictingHash = [];
                if (retained is not null)
                {
                    if (retained.MembershipEpoch <= 0 || retained.MembershipEpoch > user.MembershipEpoch)
                        throw new SyncStateUnavailableException("A retained user snapshot has an invalid historical membership epoch.");
                    if (retained.Status is UserSyncSnapshotStatus.Pending or UserSyncSnapshotStatus.LocalPublished or UserSyncSnapshotStatus.MergedReceipt)
                    {
                        if (retained.OriginRevision <= 0 || retained.SnapshotHash.Length != SyncConstants.SyncDeltaPayloadHashBytes)
                            throw new SyncStateUnavailableException("A retained user snapshot has invalid revision metadata.");

                        if (item.HighestStoredRevision < retained.OriginRevision ||
                            (item.HighestStoredRevision == retained.OriginRevision &&
                             !Hashing.Verify(item.HighestStoredSnapshotHash, retained.SnapshotHash)))
                        {
                            throw new SyncStateUnavailableException("Retained snapshot is newer than, or conflicts with, durable revision knowledge.");
                        }

                        storedRevision = retained.OriginRevision;
                        storedHash = retained.SnapshotHash;
                    }
                    else if (retained.Status is UserSyncSnapshotStatus.IsolatedFork or UserSyncSnapshotStatus.RetiredForkEvidence)
                    {
                        if (retained.OriginRevision <= 0 || retained.SnapshotHash.Length != SyncConstants.SyncDeltaPayloadHashBytes)
                            throw new SyncStateUnavailableException("A quarantined user snapshot has invalid revision metadata.");

                        quarantinedRevision = retained.OriginRevision;
                        quarantinedHash = retained.SnapshotHash;
                        conflictingHash = retained.ConflictingSnapshotHash ?? [];
                        if (conflictingHash.Length is not (0 or SyncConstants.SyncDeltaPayloadHashBytes))
                            throw new SyncStateUnavailableException("A quarantined user snapshot has an invalid conflicting hash.");
                    }
                }

                if (storedRevision <= 0 && item.HighestMergedRevision <= 0 &&
                    quarantinedRevision <= 0 && item.HighestStoredRevision <= 0)
                {
                    continue;
                }

                totalEntries++;
                if (totalEntries > SyncConstants.MaxUserSnapshotInventoryEntries)
                    throw new InvalidOperationException("The user snapshot inventory safety limit was reached.");

                var revisionInventory = new UserSnapshotRevisionInventory
                {
                    OriginDeviceId = item.OriginDeviceId.ToString("N"),
                    OriginInstanceId = item.OriginInstanceId.ToString("N"),
                    UserKeyEpoch = item.UserKeyEpoch,
                    HighestStoredRevision = storedRevision,
                    HighestStoredSnapshotHash = ByteString.CopyFrom(storedHash),
                    HighestMergedRevision = item.HighestMergedRevision,
                    QuarantinedRevision = quarantinedRevision,
                    QuarantinedSnapshotHash = ByteString.CopyFrom(quarantinedHash),
                    ConflictingSnapshotHash = ByteString.CopyFrom(conflictingHash),
                    KnownSnapshotRevision = item.HighestStoredRevision,
                    KnownSnapshotHash = ByteString.CopyFrom(item.HighestStoredSnapshotHash),
                    RetainedMembershipEpoch = storedRevision > 0 ? retained!.MembershipEpoch : 0
                };
                userInventory.Revisions.Add(revisionInventory);

                if (retained is null || retained.MembershipEpoch != user.MembershipEpoch)
                    continue;

                if (retained.Status == UserSyncSnapshotStatus.LocalPublished &&
                    retained.OriginDeviceId == _identity.LocalDeviceId &&
                    retained.OriginInstanceId == _identity.OriginInstanceId)
                {
                    localPublication = retained;
                    localPublicationInventory = revisionInventory;
                }
                else if (retained.Status == UserSyncSnapshotStatus.MergedReceipt &&
                         retained.OriginDeviceId == peer.Id &&
                         retained.OriginRevision <= item.HighestMergedRevision &&
                         Hashing.Verify(retained.OriginSignPublicKey, peer.SignPublicKey))
                {
                    peerSnapshot = retained;
                }
            }

            if (localPublicationInventory is not null && localPublication is not null && peerSnapshot is not null &&
                await IsEquivalentForPeerAsync(user, localPublication, peerSnapshot, ct))
            {
                localPublicationInventory.EquivalentPeerSnapshotHash = ByteString.CopyFrom(peerSnapshot.SnapshotHash);
            }

            result.Users.Add(userInventory);
            }, ct);
        }

        return result;
    }


    private async Task<bool> IsEquivalentForPeerAsync(
        User user,
        UserSnapshotInventoryMetadata localPublication,
        UserSnapshotInventoryMetadata peerSnapshot,
        CancellationToken ct)
    {
        if (_keyResolver is null || _bundleVerification is null)
            return false;

        var cacheKey = (typeof(UserSnapshotAntiEntropyService),
            Convert.ToHexString(localPublication.SnapshotHash), Convert.ToHexString(peerSnapshot.SnapshotHash));
        if (_equivalenceCache is not null && _equivalenceCache.TryGetValue(cacheKey, out bool cached))
            return cached;

        try
        {
            if (!_keyResolver.TryResolve(user, out var key, out var confidence) || key is null)
                return false;

            using (key)
            {
                var local = await ReadInventorySnapshotAsync(localPublication, ct);
                if (local is null)
                    return false;
                var peer = await ReadInventorySnapshotAsync(peerSnapshot, ct);
                if (peer is null)
                    return false;
                var peerCoverage = peer.Coverage.ToDictionary(
                    entry => (entry.OriginDeviceId, entry.OriginInstanceId, entry.UserKeyEpoch),
                    entry => entry.OriginRevision);
                if (!local.Coverage.Any(entry => entry.OriginDeviceId == peer.OriginDeviceId &&
                        entry.OriginInstanceId == peer.OriginInstanceId && entry.UserKeyEpoch == peer.UserKeyEpoch &&
                        entry.OriginRevision >= peer.OriginRevision) ||
                    local.Coverage.Any(entry =>
                        (entry.OriginDeviceId != local.OriginDeviceId || entry.OriginInstanceId != local.OriginInstanceId ||
                         entry.UserKeyEpoch != local.UserKeyEpoch) &&
                        peerCoverage.GetValueOrDefault((entry.OriginDeviceId, entry.OriginInstanceId, entry.UserKeyEpoch)) <
                        entry.OriginRevision) ||
                    local.User.GeneralUserDataVersion != peer.User.GeneralUserDataVersion ||
                    !local.User.UsernameHash.AsSpan().SequenceEqual(peer.User.UsernameHash) ||
                    !local.User.UsernameSalt.AsSpan().SequenceEqual(peer.User.UsernameSalt) ||
                    !local.User.PasswordSalt.AsSpan().SequenceEqual(peer.User.PasswordSalt) ||
                    !local.User.DeviceIds.ToHashSet().SetEquals(peer.User.DeviceIds))
                {
                    return false;
                }

                await _membershipAuthorization.VerifySnapshotAuthorAsync(local, ct);
                var peerAuthorization = await _membershipAuthorization.VerifySnapshotAuthorAsync(peer, ct);
                if (!peerAuthorization.IsActive)
                    return false;

                using var localResult = await _bundleVerification.VerifySnapshotAsync(local, key, confidence, ct);
                using var peerResult = await _bundleVerification.VerifySnapshotAsync(peer, key, confidence, ct);
                if (!localResult.IsHealthy || !peerResult.IsHealthy)
                    return false;

                var localBundle = localResult.VerifiedBundle!;
                var peerBundle = peerResult.VerifiedBundle!;
                // Verification binds the plaintext blob hashes (including item versions) to
                // each signed envelope. Deletions still need the reporting device's coverage.
                var equivalent = !TombstoneGarbageCollectionRules.EnumerateTombstones(localBundle).Any() &&
                    Hashing.Verify(localBundle.UserData.GeneralUserDataIntegrityHash, peerBundle.UserData.GeneralUserDataIntegrityHash) &&
                    Hashing.Verify(localBundle.UserData.UserPasswordsDataIntegrityHash, peerBundle.UserData.UserPasswordsDataIntegrityHash) &&
                    Hashing.Verify(localBundle.UserData.UserDevicesDataIntegrityHash, peerBundle.UserData.UserDevicesDataIntegrityHash);
                _equivalenceCache?.Set(cacheKey, equivalent, TimeSpan.FromMinutes(15));
                return equivalent;
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or UnauthorizedAccessException or
            JsonException or CryptographicException or InvalidDataIntegrityException)
        {
            // Failure to prove equivalence leaves the normal exact-envelope transfer available.
            return false;
        }
    }


    public async Task<UserSnapshotInventoryExchangeReply> BuildInventoryReplyAsync(
        Guid peerDeviceId,
        UserSnapshotInventoryExchangeRequest remoteInventory,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(remoteInventory);
        var localInventory = await BuildInventoryAsync(peerDeviceId, ct);
        ValidateRemoteInventory(remoteInventory, localInventory);

        var reply = new UserSnapshotInventoryExchangeReply();
        reply.Users.AddRange(localInventory.Users);
        reply.RequestedSnapshots.AddRange(FindMissingSnapshots(localInventory, remoteInventory.Users, peerDeviceId));
        return reply;
    }


    public IReadOnlyList<UserSnapshotRequest> FindMissingSnapshots(
        UserSnapshotInventoryExchangeRequest localInventory,
        IEnumerable<UserSnapshotUserInventory> remoteInventory,
        Guid? authenticatedPeerId = null)
    {
        ArgumentNullException.ThrowIfNull(localInventory);
        ArgumentNullException.ThrowIfNull(remoteInventory);

        var remoteUsers = remoteInventory.ToList();
        var remoteRequest = new UserSnapshotInventoryExchangeRequest();
        remoteRequest.Users.AddRange(remoteUsers);
        ValidateRemoteInventory(remoteRequest, localInventory);

        var localUsers = localInventory.Users.ToDictionary(ParseUserId);
        var requests = new List<UserSnapshotRequest>();
        var seen = new HashSet<(Guid UserId, Guid OriginDeviceId, Guid OriginInstanceId, long KeyEpoch, long Revision)>();

        foreach (var remoteUser in remoteUsers.OrderBy(ParseUserId))
        {
            var userId = ParseUserId(remoteUser);
            if (!localUsers.TryGetValue(userId, out var localUser) ||
                localUser.UserKeyEpoch != remoteUser.UserKeyEpoch ||
                localUser.MembershipEpoch != remoteUser.MembershipEpoch)
            {
                continue;
            }

            var localEntries = localUser.Revisions.ToDictionary(ParseRevisionKey);
            var ownEntry = authenticatedPeerId.HasValue
                ? localEntries.GetValueOrDefault((_identity.LocalDeviceId, _identity.OriginInstanceId, localUser.UserKeyEpoch))
                : null;
            foreach (var remoteEntry in remoteUser.Revisions
                         .OrderBy(entry => ParseGuid(entry.OriginDeviceId, "origin device"))
                         .ThenBy(entry => ParseGuid(entry.OriginInstanceId, "origin instance")))
            {
                ValidateRevision(remoteEntry, remoteUser.UserKeyEpoch, remoteUser.MembershipEpoch);
                if (remoteEntry.HighestStoredRevision <= 0)
                    continue;

                var key = ParseRevisionKey(remoteEntry);
                localEntries.TryGetValue(key, out var localEntry);
                if (localEntry is not null && localEntry.QuarantinedRevision > 0)
                    continue;
                var sameKnownBadRevision = localEntry is not null &&
                                           localEntry.HighestStoredRevision == 0 &&
                                           localEntry.HighestMergedRevision < localEntry.KnownSnapshotRevision &&
                                           localEntry.KnownSnapshotRevision == remoteEntry.HighestStoredRevision &&
                                           localEntry.KnownSnapshotHash.Length == SyncConstants.SyncDeltaPayloadHashBytes &&
                                           CryptographicOperations.FixedTimeEquals(
                                               localEntry.KnownSnapshotHash.Span,
                                               remoteEntry.HighestStoredSnapshotHash.Span);
                if (sameKnownBadRevision)
                    continue;

                var sameKnownRevisionFork = localEntry is not null &&
                                            localEntry.KnownSnapshotRevision == remoteEntry.HighestStoredRevision &&
                                            localEntry.KnownSnapshotHash.Length == SyncConstants.SyncDeltaPayloadHashBytes &&
                                            !CryptographicOperations.FixedTimeEquals(
                                                localEntry.KnownSnapshotHash.Span,
                                                remoteEntry.HighestStoredSnapshotHash.Span);
                // A newer retained envelope from the same immutable origin/key namespace
                // dominates an older retained envelope because published coverage is monotonic.
                // Durable "known" revision metadata is deliberately not enough here: the exact
                // signed envelope may no longer be retained locally and therefore cannot serve as
                // authenticated causal-GC receipt evidence.
                if (localEntry is not null &&
                    localEntry.HighestStoredRevision > remoteEntry.HighestStoredRevision)
                    continue;

                var needsSnapshot = sameKnownRevisionFork ||
                                    localEntry is null ||
                                    localEntry.HighestStoredRevision < remoteEntry.HighestStoredRevision ||
                                    (localEntry.HighestStoredRevision == remoteEntry.HighestStoredRevision &&
                                     !CryptographicOperations.FixedTimeEquals(
                                         localEntry.HighestStoredSnapshotHash.Span,
                                         remoteEntry.HighestStoredSnapshotHash.Span));
                if (!needsSnapshot)
                    continue;

                // Honor the sender's hint only for its own publication and only while our
                // exact authored snapshot is still retained and incorporated locally.
                // Fork checks and receipt-only requests take precedence.
                if (!sameKnownRevisionFork && key.OriginDeviceId == authenticatedPeerId &&
                    (localEntry is null || localEntry.HighestMergedRevision < remoteEntry.HighestStoredRevision) &&
                    ownEntry is { HighestStoredRevision: > 0, QuarantinedRevision: 0 } &&
                    ownEntry.HighestMergedRevision >= ownEntry.HighestStoredRevision &&
                    ownEntry.RetainedMembershipEpoch == localUser.MembershipEpoch &&
                    remoteEntry.RetainedMembershipEpoch == localUser.MembershipEpoch &&
                    remoteEntry.EquivalentPeerSnapshotHash.Length > 0 &&
                    remoteEntry.EquivalentPeerSnapshotHash.Equals(ownEntry.HighestStoredSnapshotHash))
                {
                    continue;
                }

                var originDeviceId = ParseGuid(remoteEntry.OriginDeviceId, "origin device");
                var originInstanceId = ParseGuid(remoteEntry.OriginInstanceId, "origin instance");
                var requestKey = (userId, originDeviceId, originInstanceId, remoteEntry.UserKeyEpoch, remoteEntry.HighestStoredRevision);
                if (!seen.Add(requestKey))
                    continue;

                requests.Add(new UserSnapshotRequest
                {
                    UserId = userId.ToString("N"),
                    OriginDeviceId = originDeviceId.ToString("N"),
                    OriginInstanceId = originInstanceId.ToString("N"),
                    OriginRevision = remoteEntry.HighestStoredRevision,
                    UserKeyEpoch = remoteEntry.UserKeyEpoch,
                    MembershipEpoch = remoteEntry.RetainedMembershipEpoch,
                    ExpectedSnapshotHash = remoteEntry.HighestStoredSnapshotHash
                });

                if (requests.Count >= SyncConstants.MaxUserSnapshotRequestsPerCall)
                    return requests;
            }
        }

        return requests;
    }


    public async Task<IReadOnlyList<NetworkDelta>> BuildRequestedSnapshotDeltasAsync(
        Guid peerDeviceId,
        IEnumerable<UserSnapshotRequest> requests,
        CancellationToken ct = default)
    {
        if (_scopes is not null)
        {
            using var scope = _scopes.CreateScope();
            return await ((UserSnapshotAntiEntropyService)scope.ServiceProvider
                .GetRequiredService<IUserSnapshotAntiEntropyService>()).BuildRequestedSnapshotDeltasCoreAsync(
                    peerDeviceId, requests, ct);
        }
        return await BuildRequestedSnapshotDeltasCoreAsync(peerDeviceId, requests, ct);
    }


    private async Task<IReadOnlyList<NetworkDelta>> BuildRequestedSnapshotDeltasCoreAsync(
        Guid peerDeviceId, IEnumerable<UserSnapshotRequest> requests, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(requests);
        var requestList = requests.ToList();
        if (requestList.Count > SyncConstants.MaxUserSnapshotRequestsPerCall)
            throw new InvalidDataException("Too many user snapshot requests were supplied.");

        var peer = await _devices.GetByIdWithUserDevicesAsync(peerDeviceId, ct)
            ?? throw new UnauthorizedAccessException("The requesting peer is unknown.");
        if (!peer.IsTrusted || peer.IsBlocked)
            throw new UnauthorizedAccessException("The requesting peer is not authorized.");

        var results = new List<NetworkDelta>();
        var seen = new HashSet<(Guid UserId, Guid OriginDeviceId, Guid OriginInstanceId, long KeyEpoch, long Revision)>();
        long totalBytes = 0;

        foreach (var request in requestList
                     .OrderBy(request => ParseGuid(request.UserId, "user"))
                     .ThenBy(request => ParseGuid(request.OriginDeviceId, "origin device"))
                     .ThenBy(request => ParseGuid(request.OriginInstanceId, "origin instance"))
                     .ThenBy(request => request.OriginRevision))
        {
            var userId = ParseGuid(request.UserId, "user");
            var originDeviceId = ParseGuid(request.OriginDeviceId, "origin device");
            var originInstanceId = ParseGuid(request.OriginInstanceId, "origin instance");
            ValidateRequest(request);

            if (_deletionBarriers is not null && await _deletionBarriers.ExistsAsync(userId, ct))
                throw new SyncStateUnavailableException("The requested account identity is permanently deleted; ordinary snapshots are no longer relayable.");

            var requestKey = (userId, originDeviceId, originInstanceId, request.UserKeyEpoch, request.OriginRevision);
            if (!seen.Add(requestKey))
                throw new InvalidDataException("A duplicate user snapshot request was supplied.");

            if (!await _localUsers.IsSyncOnAsync(userId, ct))
                throw new SyncStateUnavailableException("The local synchronization route is disabled.");
            if (!await _userDevices.HasActiveLinkAsync(userId, peerDeviceId, ct))
            {
                throw new UnauthorizedAccessException("The requesting peer cannot access this user.");
            }

            var user = await _users.GetDetachedByIdAsync(userId, ct)
                ?? throw new UnauthorizedAccessException("The requested user does not exist locally.");
            if (user.KeyEpoch != request.UserKeyEpoch || request.MembershipEpoch > user.MembershipEpoch)
                throw new SyncStateUnavailableException("The requested snapshot epoch is not safely available from canonical state.");

            var snapshot = await _snapshots.GetExactAsync(
                userId,
                originDeviceId,
                originInstanceId,
                request.UserKeyEpoch,
                request.OriginRevision,
                ct) ?? throw new SyncStateUnavailableException("The requested exact user snapshot is not stored locally.");

            if (snapshot.Status is not (UserSyncSnapshotStatus.Pending or UserSyncSnapshotStatus.LocalPublished or UserSyncSnapshotStatus.MergedReceipt))
                throw new SyncStateUnavailableException("The requested user snapshot is not relayable.");
            if (snapshot.MembershipEpoch != request.MembershipEpoch)
                throw new InvalidDataException("The requested user snapshot membership epoch does not match.");
            if (!Hashing.Verify(snapshot.SnapshotHash, request.ExpectedSnapshotHash.Span))
                throw new InvalidDataException("The requested user snapshot hash does not match the stored envelope.");

            NetworkDelta delta;
            try
            {
                var envelope = Deserialize(snapshot.EnvelopePayload, snapshot.SnapshotHash);
                await _membershipAuthorization.VerifySnapshotAuthorAsync(envelope, ct);
                delta = await _deltaBuilder.BuildUserSnapshotRelayAsync(snapshot, peer, ct);
            }
            catch (Exception ex) when (ex is InvalidDataException or UnauthorizedAccessException)
            {
                throw new SyncStateUnavailableException("The retained local snapshot could not be verified.", ex);
            }
            totalBytes += delta.Payload.Length;
            if (totalBytes > SyncConstants.MaxIncomingDeltaTotalBytesPerCall)
                throw new SyncStateUnavailableException("The requested user snapshot relay batch is too large.");

            results.Add(delta);
        }

        return results;
    }


    private async Task<Device> LoadAuthorizedPeerAsync(Guid peerDeviceId, CancellationToken ct)
    {
        if (peerDeviceId == Guid.Empty)
            throw new ArgumentException("Peer device id is invalid.", nameof(peerDeviceId));

        var peer = await _devices.GetByIdWithUserDevicesAsync(peerDeviceId, ct)
            ?? throw new UnauthorizedAccessException("The inventory peer is unknown.");
        if (!peer.IsTrusted || peer.IsBlocked)
            throw new UnauthorizedAccessException("The inventory peer is not authorized.");
        return peer;
    }


    private async Task<IReadOnlyList<User>> LoadEligibleUsersAsync(Guid peerDeviceId, CancellationToken ct)
    {
        if (peerDeviceId == Guid.Empty)
            throw new ArgumentException("Peer device id is invalid.", nameof(peerDeviceId));

        var peerLinks = await _userDevices.ListByDeviceAsync(peerDeviceId, ct);
        var localUserIds = (await _localUsers.ListSyncOnUserIdsAsync(ct)).ToHashSet();
        var eligibleIds = peerLinks
            .Where(link => !link.IsDeleted && link.IsSyncOn && localUserIds.Contains(link.UserId))
            .Select(link => link.UserId)
            .Distinct()
            .OrderBy(id => id)
            .ToArray();

        if (eligibleIds.Length > SyncConstants.MaxUserSnapshotInventoryUsers)
            throw new InvalidOperationException("The user snapshot inventory user limit was reached.");

        var unfenced = eligibleIds.Where(id => _criticalIngress?.IsSuspended(id) != true).ToArray();
        return await _users.ListByIdsAsync(unfenced, ct);
    }


    private void ValidateRemoteInventory(
        UserSnapshotInventoryExchangeRequest remote,
        UserSnapshotInventoryExchangeRequest local)
    {
        if (remote.Users.Count > SyncConstants.MaxUserSnapshotInventoryUsers)
            throw new InvalidDataException("The remote user snapshot inventory contains too many users.");

        var allowedUsers = local.Users.ToDictionary(ParseUserId);
        var seenUsers = new HashSet<Guid>();
        var entryCount = 0;
        foreach (var user in remote.Users)
        {
            var userId = ParseUserId(user);
            if (!seenUsers.Add(userId))
                throw new InvalidDataException("The remote inventory contains duplicate users.");
            if (!allowedUsers.TryGetValue(userId, out var allowed))
                throw new UnauthorizedAccessException("The remote inventory contains an unauthorized user.");
            if (allowed.UserKeyEpoch != user.UserKeyEpoch ||
                allowed.MembershipEpoch != user.MembershipEpoch)
                throw new SyncStateUnavailableException("The user epoch changed while peer inventories were exchanged.");

            var seenEntries = new HashSet<(Guid, Guid, long)>();
            foreach (var entry in user.Revisions)
            {
                entryCount++;
                if (entryCount > SyncConstants.MaxUserSnapshotInventoryEntries)
                    throw new InvalidDataException("The remote user snapshot inventory contains too many revision entries.");
                ValidateRevision(entry, user.UserKeyEpoch, user.MembershipEpoch);
                if (!seenEntries.Add(ParseRevisionKey(entry)))
                    throw new InvalidDataException("The remote inventory contains duplicate origin revision namespaces.");
            }
        }
    }


    private void ValidateRevision(
        UserSnapshotRevisionInventory entry,
        long expectedKeyEpoch,
        long currentMembershipEpoch)
    {
        _ = ParseGuid(entry.OriginDeviceId, "origin device");
        _ = ParseGuid(entry.OriginInstanceId, "origin instance");
        if (entry.UserKeyEpoch <= 0 || entry.UserKeyEpoch != expectedKeyEpoch)
            throw new InvalidDataException("The inventory key epoch is invalid.");
        if (entry.HighestStoredRevision < 0 || entry.HighestMergedRevision < 0)
            throw new InvalidDataException("The inventory revision is invalid.");
        if (entry.HighestStoredRevision > 0 && entry.HighestStoredSnapshotHash.Length != SyncConstants.SyncDeltaPayloadHashBytes)
            throw new InvalidDataException("The inventory stored revision hash is invalid.");
        if (entry.EquivalentPeerSnapshotHash.Length is not (0 or SyncConstants.SyncDeltaPayloadHashBytes) ||
            (entry.HighestStoredRevision == 0 && entry.EquivalentPeerSnapshotHash.Length != 0))
            throw new InvalidDataException("The inventory equivalent snapshot hash is invalid.");
        if (entry.HighestStoredRevision == 0 && entry.HighestStoredSnapshotHash.Length != 0)
            throw new InvalidDataException("The inventory contains a hash without a stored revision.");
        if (entry.HighestStoredRevision > 0 &&
            (entry.RetainedMembershipEpoch <= 0 || entry.RetainedMembershipEpoch > currentMembershipEpoch))
        {
            throw new InvalidDataException("The inventory retained snapshot membership epoch is invalid.");
        }
        if (entry.HighestStoredRevision == 0 && entry.RetainedMembershipEpoch != 0)
            throw new InvalidDataException("The inventory contains a retained membership epoch without a stored revision.");
        if (entry.QuarantinedRevision < 0)
            throw new InvalidDataException("The inventory quarantine revision is invalid.");
        if (entry.QuarantinedRevision > 0 && entry.QuarantinedSnapshotHash.Length != SyncConstants.SyncDeltaPayloadHashBytes)
            throw new InvalidDataException("The inventory quarantined snapshot hash is invalid.");
        if (entry.QuarantinedRevision == 0 &&
            (entry.QuarantinedSnapshotHash.Length != 0 || entry.ConflictingSnapshotHash.Length != 0))
        {
            throw new InvalidDataException("The inventory contains quarantine hashes without a quarantined revision.");
        }
        if (entry.ConflictingSnapshotHash.Length is not (0 or SyncConstants.SyncDeltaPayloadHashBytes))
            throw new InvalidDataException("The inventory conflicting snapshot hash is invalid.");
        if (entry.HighestStoredRevision > 0 && entry.QuarantinedRevision > 0)
            throw new InvalidDataException("An inventory namespace cannot be both relayable and quarantined.");
        if (entry.KnownSnapshotRevision < 0)
            throw new InvalidDataException("The inventory known snapshot revision is invalid.");
        if (entry.KnownSnapshotRevision > 0 && entry.KnownSnapshotHash.Length != SyncConstants.SyncDeltaPayloadHashBytes)
            throw new InvalidDataException("The inventory known snapshot hash is invalid.");
        if (entry.KnownSnapshotRevision == 0 && entry.KnownSnapshotHash.Length != 0)
            throw new InvalidDataException("The inventory contains a known hash without a known revision.");
        if (entry.HighestStoredRevision > entry.KnownSnapshotRevision)
            throw new InvalidDataException("The inventory retained snapshot is newer than durable known revision metadata.");
        if (entry.HighestStoredRevision > 0 &&
            entry.KnownSnapshotRevision == entry.HighestStoredRevision &&
            !CryptographicOperations.FixedTimeEquals(
                entry.KnownSnapshotHash.Span,
                entry.HighestStoredSnapshotHash.Span))
        {
            throw new InvalidDataException("The inventory retained and known snapshot hashes conflict at the same revision.");
        }
    }


    private void ValidateRequest(UserSnapshotRequest request)
    {
        if (request.OriginRevision <= 0 || request.UserKeyEpoch <= 0 || request.MembershipEpoch <= 0)
            throw new InvalidDataException("The requested user snapshot revision or epoch is invalid.");
        if (request.ExpectedSnapshotHash.Length != SyncConstants.SyncDeltaPayloadHashBytes)
            throw new InvalidDataException("The requested user snapshot hash is invalid.");
    }


    private async Task<UserSnapshotEnvelope?> ReadInventorySnapshotAsync(UserSnapshotInventoryMetadata selected, CancellationToken ct)
    {
        var payload = await _snapshots.ReadInventoryEnvelopeAsync(selected, ct);
        if (payload is null)
            return null;

        var envelope = Deserialize(payload, selected.SnapshotHash);
        if (envelope.UserId != selected.UserId || envelope.OriginDeviceId != selected.OriginDeviceId ||
            envelope.OriginInstanceId != selected.OriginInstanceId || envelope.UserKeyEpoch != selected.UserKeyEpoch ||
            envelope.MembershipEpoch != selected.MembershipEpoch || envelope.OriginRevision != selected.OriginRevision ||
            !Hashing.Verify(envelope.OriginSignPublicKey, selected.OriginSignPublicKey))
        {
            throw new InvalidDataException("The selected user snapshot metadata does not match its immutable envelope.");
        }

        return envelope;
    }


    private UserSnapshotEnvelope Deserialize(byte[] payload, byte[] snapshotHash)
    {
        var envelope = UserSnapshotEnvelopeUtil.ReadStoredEnvelope(payload);
        UserSnapshotEnvelopeUtil.ValidateStructureAndHash(envelope);
        if (!Hashing.Verify(envelope.SnapshotHash, snapshotHash))
            throw new InvalidDataException("The stored user snapshot row hash does not match its immutable envelope.");
        return envelope;
    }


    private Guid ParseUserId(UserSnapshotUserInventory user) => ParseGuid(user.UserId, "user");


    private (Guid OriginDeviceId, Guid OriginInstanceId, long KeyEpoch) ParseRevisionKey(UserSnapshotRevisionInventory entry) =>
        (ParseGuid(entry.OriginDeviceId, "origin device"), ParseGuid(entry.OriginInstanceId, "origin instance"), entry.UserKeyEpoch);


    private Guid ParseGuid(string value, string fieldName)
    {
        if (!Guid.TryParse(value, out var parsed) || parsed == Guid.Empty)
            throw new InvalidDataException($"The {fieldName} id is invalid.");
        return parsed;
    }
}
