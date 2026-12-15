using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Models.Encrypted;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Utils;
using PasswordManagerLocal.Common.Backend.Sync.Tombstones;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Devices;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Recovery;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Vault;
using PasswordManagerLocal.Common.Backend.Internal.Serialization;
using PasswordManagerLocal.Common.Backend.Internal.Vault;
using PasswordManagerLocal.Common.Contracts.Exceptions;

namespace PasswordManagerLocal.Common.Backend.Services.Vault;

/// <summary>
/// Encrypts and persists user-data changes and optionally records them in the synchronization queue.
/// </summary>
public sealed class UserDataWriterService : IUserDataWriterService
{
    private readonly IUserDataReaderService _reader;
    private readonly IUserRepository _users;
    private readonly IInteractiveUserDataStateAccessor _interactiveState;
    private readonly IUserLookupService _lookup;
    private readonly ISyncChangeQueueService _syncQueue;
    private readonly IUserDataBundleIntegrityService _integrity;
    private readonly IUserDataPersistenceValidator _validator;
    private readonly IUserSyncStateRepository _syncStates;
    private readonly IDeviceIdentityService _identity;
    private readonly IUserLifecycleCoordinator _lifecycle;
    private readonly IUnitOfWork _uow;
    private readonly IUserLoginIdentityProjectionService _loginIdentities;
    private readonly IUserCanonicalHealthService? _canonicalHealth;
    private readonly IUserSyncFaultService? _syncFaults;

    public UserDataWriterService(
        IUserRepository users,
        IUserDataReaderService reader,
        IInteractiveUserDataStateAccessor interactiveState,
        IUserLookupService lookup,
        ISyncChangeQueueService syncQueue,
        IUserDataBundleIntegrityService integrity,
        IUserDataPersistenceValidator validator,
        IUserSyncStateRepository syncStates,
        IDeviceIdentityService identity,
        IUserLifecycleCoordinator lifecycle,
        IUnitOfWork uow,
        IUserLoginIdentityProjectionService loginIdentities,
        IUserCanonicalHealthService? canonicalHealth = null,
        IUserSyncFaultService? syncFaults = null)
    {
        _reader = reader;
        _users = users;
        _interactiveState = interactiveState;
        _lookup = lookup;
        _syncQueue = syncQueue;
        _integrity = integrity;
        _validator = validator;
        _syncStates = syncStates;
        _identity = identity;
        _lifecycle = lifecycle;
        _uow = uow;
        _loginIdentities = loginIdentities;
        _canonicalHealth = canonicalHealth;
        _syncFaults = syncFaults;
    }




    public Task ExecuteMutationAsync(Guid token, Func<CancellationToken, Task> mutation, CancellationToken ct = default)
    {
        var userId = _interactiveState.GetUserIdFromToken(token);
        return _lifecycle.ExecuteAsync(userId, async inner =>
        {
            await EnsureWritableAsync(userId, inner);
            await mutation(inner);
        }, ct);
    }


    private async Task EnsureWritableAsync(Guid userId, CancellationToken ct)
    {
        if (_syncFaults is not null && await _syncFaults.HasTerminalFaultAsync(userId, ct))
            throw new SyncStateUnavailableException("This profile requires secure device recovery before changes can be saved.");
    }


    public Task ExecuteMutationsAsync(Guid firstToken, Guid secondToken, Func<CancellationToken, Task> mutation, CancellationToken ct = default)
    {
        var first = _interactiveState.GetUserIdFromToken(firstToken);
        var second = _interactiveState.GetUserIdFromToken(secondToken);
        // Stable ordering prevents opposite-direction profile exports from deadlocking.
        if (first.CompareTo(second) > 0) (first, second) = (second, first);
        return _lifecycle.ExecuteAsync(first, inner => _lifecycle.ExecuteAsync(second, async owned =>
        {
            await EnsureWritableAsync(first, owned);
            if (second != first) await EnsureWritableAsync(second, owned);
            await mutation(owned);
        }, inner), ct);
    }


    public async Task AddNewUserAsync(User user, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        user.LastModifiedAt = now;
        EnsureBlobTimestamps(user, now);
        user.GenerateIntegrityHash();
        await _users.AddAsync(user, ct);
        if (_canonicalHealth is not null)
            await _canonicalHealth.UpdateCheckpointAsync(user, ct);
        await _uow.FlushWritesAsync(ct);
    }


    public Task UpdateUserAsync(User user, CancellationToken ct = default) =>
        UpdateUserAsync(user, false, ct);


    public async Task UpdateUserAsync(User user, bool enqueueSync, CancellationToken ct = default)
    {
        await EnsureWritableAsync(user.UId, ct);
        user.LastModifiedAt = DateTimeOffset.UtcNow;
        user.GenerateIntegrityHash();
        _users.Update(user);
        if (_canonicalHealth is not null)
            await _canonicalHealth.UpdateCheckpointAsync(user, ct);

        if (enqueueSync)
        {
            await _syncQueue.EnqueueAsync(new SyncItem
            {
                ModelId = user.UId,
                ModelType = SyncModelType.User,
                ChangeType = SyncChangeType.Updated
            }, ct);
            return;
        }

        await _uow.FlushWritesAsync(ct);
    }


    public Task UpdateSavedKeyOnlyAsync(User user, CancellationToken ct = default) =>
        _users.UpdateSavedKeyAsync(user.UId, user.SavedKey, ct);


    public Task UpdateUserDataBundleAsync(
        UserDataBundle bundle,
        User user,
        EncryptionKey key,
        UserDataBlobKind modifiedBlobs,
        CancellationToken ct = default) =>
        UpdateUserDataBundleAsync(bundle, user, key, modifiedBlobs, false, ct);


    public Task UpdateUserDataBundleAsync(
        UserDataBundle bundle,
        User user,
        EncryptionKey key,
        UserDataBlobKind modifiedBlobs,
        bool enqueueSync,
        CancellationToken ct = default) =>
        _lifecycle.ExecuteAsync(
            user.UId,
            token => UpdateUserDataBundleUnderLifecycleAsync(bundle, user, key, modifiedBlobs, enqueueSync, token),
            ct);


    private async Task UpdateUserDataBundleUnderLifecycleAsync(
        UserDataBundle bundle,
        User user,
        EncryptionKey key,
        UserDataBlobKind modifiedBlobs,
        bool enqueueSync,
        CancellationToken ct)
    {
        await EnsureWritableAsync(user.UId, ct);
        var persisted = await _users.GetDetachedByIdAsync(user.UId, ct)
            ?? throw new UserNotFoundException();
        if (bundle.CanonicalGeneration is not null &&
            !Hashing.Verify(bundle.CanonicalGeneration, UserDataGeneration.Capture(persisted)))
            throw new InvalidOperationException("The account changed after this working bundle was read. Retry the complete mutation.");
        await AssignTombstoneCausalReferencesAsync(bundle, user, modifiedBlobs, ct);
        _validator.EnsureUserDataBundleCanBePersisted(bundle, user);
        await PersistUserDataBundleAsync(
            bundle,
            user,
            key,
            modifiedBlobs,
            forceRewriteAllBlobs: false,
            enqueueSync: enqueueSync,
            preserveLogicalTimestamps: false,
            ct: ct);
    }


    public Task UpdateUserDataBundleAsync(
        UserDataBundle bundle,
        Guid token,
        UserDataBlobKind modifiedBlobs,
        CancellationToken ct = default) =>
        UpdateUserDataBundleAsync(bundle, token, modifiedBlobs, false, ct);


    public async Task UpdateUserDataBundleAsync(
        UserDataBundle bundle,
        Guid token,
        UserDataBlobKind modifiedBlobs,
        bool enqueueSync,
        CancellationToken ct = default)
    {
        var user = await _lookup.GetAndVerifyUserAsync(token, ct);
        using var key = _interactiveState.GetEncryptionKeyFromToken(token);
        await UpdateUserDataBundleAsync(bundle, user, key, modifiedBlobs, enqueueSync, ct);
    }


    public Task CompactUserDataBundleAsync(
        UserDataBundle bundle,
        User user,
        EncryptionKey key,
        UserDataBlobKind modifiedBlobs,
        CancellationToken ct = default) =>
        _lifecycle.ExecuteAsync(
            user.UId,
            token => CompactUserDataBundleUnderLifecycleAsync(bundle, user, key, modifiedBlobs, token),
            ct);


    private async Task CompactUserDataBundleUnderLifecycleAsync(
        UserDataBundle bundle,
        User user,
        EncryptionKey key,
        UserDataBlobKind modifiedBlobs,
        CancellationToken ct)
    {
        if (modifiedBlobs.HasFlag(UserDataBlobKind.Passwords))
            TombstoneCausalReferenceUtil.Validate(bundle.UserPasswordsData);
        if (modifiedBlobs.HasFlag(UserDataBlobKind.Devices))
            TombstoneCausalReferenceUtil.Validate(bundle.UserDevicesData);

        _validator.EnsureUserDataBundleCanBePersisted(bundle, user);
        await PersistUserDataBundleAsync(
            bundle,
            user,
            key,
            modifiedBlobs,
            forceRewriteAllBlobs: false,
            enqueueSync: false,
            preserveLogicalTimestamps: true,
            ct: ct);
    }


    public async Task ReencryptUserDataBundleWithNewKeysAsync(
        UserDataBundle bundle,
        User user,
        EncryptionKey newUserKey,
        bool enqueueSync,
        CancellationToken ct = default)
    {
        _validator.EnsureUserDataBundleCanBePersisted(bundle, user);
        _integrity.VerifyUntrustedBundle(bundle);
        UserDataKeyUtil.ReplaceUserBlobKeys(bundle.UserData);
        await PersistUserDataBundleAsync(
            bundle,
            user,
            newUserKey,
            UserDataBlobKind.None,
            forceRewriteAllBlobs: true,
            enqueueSync: enqueueSync,
            preserveLogicalTimestamps: false,
            ct: ct);
    }


    private async Task AssignTombstoneCausalReferencesAsync(
        UserDataBundle bundle,
        User user,
        UserDataBlobKind modifiedBlobs,
        CancellationToken ct)
    {
        if (!modifiedBlobs.HasFlag(UserDataBlobKind.Passwords) &&
            !modifiedBlobs.HasFlag(UserDataBlobKind.Devices))
        {
            return;
        }

        var state = await _syncStates.GetAsync(user.UId, ct);
        var isNew = state is null;
        if (state is null)
        {
            state = new UserSyncState
            {
                UserId = user.UId,
                LocalOriginInstanceId = _identity.OriginInstanceId,
                NextOriginRevision = 1,
                LastUpdatedAtUtc = DateTimeOffset.UtcNow
            };
            await _syncStates.AddAsync(state, ct);
        }
        else if (state.LocalOriginInstanceId != _identity.OriginInstanceId)
        {
            state.LocalOriginInstanceId = _identity.OriginInstanceId;
            state.NextOriginRevision = 1;
            state.LastPublishedContentHash = [];
            state.LastUpdatedAtUtc = DateTimeOffset.UtcNow;
            _syncStates.Update(state);
        }

        if (state.NextOriginRevision <= 0)
            throw new InvalidOperationException("The next local user snapshot revision is invalid.");

        var changed = TombstoneCausalReferenceUtil.AssignAndValidate(
            bundle,
            _identity.LocalDeviceId,
            _identity.OriginInstanceId,
            user.KeyEpoch,
            user.MembershipEpoch,
            state.NextOriginRevision,
            modifiedBlobs);
        if (changed != UserDataBlobKind.None && !isNew)
        {
            state.LastUpdatedAtUtc = DateTimeOffset.UtcNow;
            _syncStates.Update(state);
        }
    }


    private async Task PersistUserDataBundleAsync(
        UserDataBundle bundle,
        User user,
        EncryptionKey userKey,
        UserDataBlobKind modifiedBlobs,
        bool forceRewriteAllBlobs,
        bool enqueueSync,
        bool preserveLogicalTimestamps,
        CancellationToken ct)
    {
        await EnsureWritableAsync(user.UId, ct);
        _integrity.UpdateModifiedBlobIntegrity(bundle, modifiedBlobs);
        _validator.EnsureUserDataBundleCanBePersisted(bundle, user);

        var rewrittenChildren = forceRewriteAllBlobs ? UserDataBlobKind.All : modifiedBlobs;
        var encrypted = await UserDataBlobCodec.EncryptBundleAsync(bundle, userKey, rewrittenChildren, ct);

        // Verify the candidate ciphertext before updating the canonical user, signing,
        // or enqueueing. This also checks every child retained by a partial update.
        var candidate = new User
        {
            UId = user.UId,
            KeyEpoch = user.KeyEpoch,
            MembershipEpoch = user.MembershipEpoch,
            EncryptedPayload = encrypted.Root,
            EncryptedGeneralUserDataPayload = encrypted.General ?? user.EncryptedGeneralUserDataPayload,
            EncryptedUserPasswordsDataPayload = encrypted.Passwords ?? user.EncryptedUserPasswordsDataPayload,
            EncryptedUserDevicesDataPayload = encrypted.Devices ?? user.EncryptedUserDevicesDataPayload
        };
        try
        {
            using var verified = await _reader.GetAndVerifyUserDataBundleAsync(candidate, userKey, ct);
        }
        catch
        {
            encrypted.Clear();
            throw;
        }

        var now = DateTimeOffset.UtcNow;
        if (!preserveLogicalTimestamps && (modifiedBlobs != UserDataBlobKind.None || forceRewriteAllBlobs))
            user.UserDataLastModifiedAt = now;

        if (encrypted.General is not null)
        {
            if (!preserveLogicalTimestamps)
                user.GeneralUserDataLastModifiedAt = now;
            user.EncryptedGeneralUserDataPayload = candidate.EncryptedGeneralUserDataPayload;
        }

        if (encrypted.Passwords is not null)
        {
            if (!preserveLogicalTimestamps)
                user.UserPasswordsDataLastModifiedAt = now;
            user.EncryptedUserPasswordsDataPayload = candidate.EncryptedUserPasswordsDataPayload;
        }

        if (encrypted.Devices is not null)
        {
            if (!preserveLogicalTimestamps)
                user.UserDevicesDataLastModifiedAt = now;
            user.EncryptedUserDevicesDataPayload = candidate.EncryptedUserDevicesDataPayload;
        }

        user.EncryptedPayload = candidate.EncryptedPayload;

        if (encrypted.General is not null)
        {
            user.SetGeneralUserDataVersion(bundle.GeneralUserData.Version);
            await _loginIdentities.SetCanonicalAsync(user, bundle.GeneralUserData.Version, ct);
        }

        if (preserveLogicalTimestamps)
        {
            user.GenerateIntegrityHash();
            _users.Update(user);
            if (_canonicalHealth is not null)
                await _canonicalHealth.UpdateCheckpointAsync(user, ct);
            await _uow.FlushWritesAsync(ct);
        }
        else
        {
            await UpdateUserAsync(user, enqueueSync, ct);
        }
        // Capture after metadata, integrity and persistence have reached the committed generation.
        bundle.CanonicalGeneration = UserDataGeneration.Capture(user);
    }


    private void EnsureBlobTimestamps(User user, DateTimeOffset value)
    {
        if (user.UserDataLastModifiedAt == default)
            user.UserDataLastModifiedAt = value;
        if (user.GeneralUserDataLastModifiedAt == default)
            user.GeneralUserDataLastModifiedAt = value;
        if (user.UserPasswordsDataLastModifiedAt == default)
            user.UserPasswordsDataLastModifiedAt = value;
        if (user.UserDevicesDataLastModifiedAt == default)
            user.UserDevicesDataLastModifiedAt = value;
    }
}
