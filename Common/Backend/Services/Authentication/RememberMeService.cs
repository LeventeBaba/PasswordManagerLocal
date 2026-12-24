using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Security;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Models.Encrypted;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Utils;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Devices;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Recovery;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Vault;
using System.Security.Cryptography;
using PasswordManagerLocal.Common.Core.Exceptions;

namespace PasswordManagerLocal.Common.Backend.Services.Authentication;

public class RememberMeService : IRememberMeService
{
    private readonly ITokenService _tokens;
    private readonly IKeyVaultService _keys;
    private readonly IKeyProtector _protector;
    private readonly IRememberedKeyProtection? _rememberedKeyProtection;
    private readonly IUnitOfWork? _unitOfWork;
    private readonly IUserLookupService _lookup;
    private readonly IUserSessionService _sessions;
    private readonly IUserDataWriterService _writer;
    private readonly IUserDataReaderService _reader;
    private readonly IDeviceIdentityService _identity;
    private readonly IUserSnapshotMergeCoordinator _snapshotMerge;
    private readonly ISyncVersionClockService _versionClock;
    private readonly IUserTombstoneGarbageCollector? _garbageCollector;
    private readonly IUserCanonicalHealthService? _canonicalHealth;
    private readonly IUserDataRecoveryCoordinator? _recoveryCoordinator;
    private readonly IUserRepository? _users;
    private readonly IUserForkRecoveryService? _forkRecovery;

    private readonly IUserLifecycleCoordinator? _lifecycle;
    private readonly IUserLoginPreparationService? _preparation;
    private readonly IUserPostLoginWorkScheduler? _postLogin;
    private readonly IAuthenticatedSessionIssuer? _sessionIssuer;
    private readonly PasswordManagerLocal.Common.Backend.Abstractions.Persistence.ICriticalControlIngressStore? _ingress;

    public RememberMeService(
        ITokenService tokens,
        IKeyVaultService keys,
        IKeyProtector protector,
        IUserLookupService lookup,
        IUserSessionService sessions,
        IUserDataWriterService writer,
        IUserDataReaderService reader,
        IDeviceIdentityService identity,
        IUserSnapshotMergeCoordinator snapshotMerge,
        ISyncVersionClockService versionClock,
        IUserTombstoneGarbageCollector? garbageCollector = null,
        IUserCanonicalHealthService? canonicalHealth = null,
        IUserDataRecoveryCoordinator? recoveryCoordinator = null,
        IUserRepository? users = null,
        IUserLifecycleCoordinator? lifecycle = null,
        IUserLoginPreparationService? preparation = null,
        IUserPostLoginWorkScheduler? postLogin = null,
        IAuthenticatedSessionIssuer? sessionIssuer = null,
        PasswordManagerLocal.Common.Backend.Abstractions.Persistence.ICriticalControlIngressStore? ingress = null,
        IUserForkRecoveryService? forkRecovery = null,
        IRememberedKeyProtection? rememberedKeyProtection = null,
        IUnitOfWork? unitOfWork = null)
    {
        _lifecycle = lifecycle;
        _preparation = preparation;
        _postLogin = postLogin;
        _sessionIssuer = sessionIssuer;
        _ingress = ingress;
        _tokens = tokens;
        _keys = keys;
        _protector = protector;
        _rememberedKeyProtection = rememberedKeyProtection;
        _unitOfWork = unitOfWork;
        _lookup = lookup;
        _sessions = sessions;
        _writer = writer;
        _reader = reader;
        _identity = identity;
        _snapshotMerge = snapshotMerge;
        _versionClock = versionClock;
        _garbageCollector = garbageCollector;
        _canonicalHealth = canonicalHealth;
        _recoveryCoordinator = recoveryCoordinator;
        _users = users;
        _forkRecovery = forkRecovery;
    }




    public async Task<IReadOnlyList<Guid>> RestoreRememberedSessionsAsync(CancellationToken ct = default)
    {
        var initializedTokens = new List<Guid>();

        // SavedKey is local-only and excluded from the canonical integrity commitment. Loading
        // raw rows here lets an independently unprotected Remember Me key repair a damaged
        // canonical row instead of being blocked by pre-recovery integrity verification.
        var usersEnabledRM = _users is null
            ? await _lookup.GetAndVerifyRememberMeEnabledUsersAsync(ct)
            : await _users.GetAllRememberMeEnabledUsersAsync(ct);
        if (usersEnabledRM.Count == 0)
            return initializedTokens;

        foreach (var user in usersEnabledRM)
        {
            if (_ingress?.IsSuspended(user.UId) == true) continue;
            Guid? token;
            try { token = await TryInitializeRememberedUserAsync(user, ct); }
            catch (PasswordManagerLocal.Common.Core.Exceptions.PendingSecurityOperationException) { continue; }
            if (token is not null)
                initializedTokens.Add(token.Value);
        }

        return initializedTokens;
    }


    public async Task<Guid> InitializeRememberMeSessionAsync(Guid userId, CancellationToken ct = default)
    {
        var user = _users is null
            ? await _lookup.GetAndVerifyUserByUidAsync(userId, ct)
            : await _users.GetByIdAsync(userId, ct) ?? throw new UserNotFoundException();
        var token = await TryInitializeRememberedUserAsync(user, ct);

        if (token is null)
            throw new InvalidTokenException();

        return token.Value;
    }


    public async Task SetRememberMeAsync(Guid token, bool rememberMe, CancellationToken ct = default)
    {
        var user = await _lookup.GetAndVerifyUserAsync(token, ct);
        if (_lifecycle is null)
            await SetRememberMeUnderLifecycleAsync(token, rememberMe, ct);
        else
            await _lifecycle.ExecuteAsync(user.UId, workCt => SetRememberMeUnderLifecycleAsync(token, rememberMe, workCt), ct);
    }


    public async Task<bool> PrepareSavedKeyAsync(User user, bool rememberMe, EncryptionKey key, CancellationToken ct)
    {
        if (!rememberMe)
        {
            user.SavedKey = null;
            return true;
        }

        var mode = _rememberedKeyProtection?.GetPreferredMode() ?? RememberedKeyMode.Compatibility;
        var currentMode = RememberedKeyBlob.GetMode(user.SavedKey);
        if (currentMode == RememberedKeyMode.Unavailable)
            return false;

        if (user.SavedKey is not null &&
            (currentMode == mode && mode != RememberedKeyMode.Compatibility ||
             currentMode != RememberedKeyMode.Compatibility && mode == RememberedKeyMode.Compatibility))
        {
            return true;
        }

        if (mode == RememberedKeyMode.Unavailable)
            return false;

        var raw = key.ExportCopy();
        try
        {
            var protectedKey = mode == RememberedKeyMode.Compatibility
                ? _protector.Protect(raw)
                : await _rememberedKeyProtection!.ProtectAsync(user, mode, raw, ct);
            if (protectedKey is null)
                return false;

            user.SavedKey = protectedKey;
            return true;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(raw);
        }
    }


    private async Task SetRememberMeUnderLifecycleAsync(Guid token, bool rememberMe, CancellationToken ct)
    {
        var user = await _lookup.GetAndVerifyUserAsync(token, ct);
        var original = user.SavedKey;
        using var key = _sessions.GetEncryptionKeyFromToken(token);
        if (!await PrepareSavedKeyAsync(user, rememberMe, key, ct))
            throw new InvalidOperationException("The saved sign-in could not be updated.");

        if (ReferenceEquals(original, user.SavedKey))
            return;

        var current = await _lookup.GetAndVerifyUserAsync(token, ct);
        if (current.UId != user.UId || current.KeyEpoch != user.KeyEpoch)
            throw new InvalidTokenException();
        if (_preparation is not null)
            await _preparation.EnsureAuthorizedAsync(user.UId, ct);

        if (_users is null)
            await _writer.UpdateSavedKeyOnlyAsync(user, ct);
        else if (!await _users.TryReplaceSavedKeyAsync(user.UId, user.KeyEpoch, original, user.SavedKey, ct))
            throw new InvalidOperationException("The saved sign-in changed during verification.");

        RetireSavedKeyWhenReplaced(user, user.KeyEpoch, RememberedKeyBlob.GetMode(original));
    }


    private Task<Guid?> TryInitializeRememberedUserAsync(User user, CancellationToken ct) =>
        _lifecycle is null
            ? InitializeRememberedUserUnderLifecycleAsync(user, ct)
            : _lifecycle.ExecuteAsync(user.UId, async innerCt =>
            {
                // The Remember Me inventory may predate a password change or device removal.
                var current = await _lookup.GetUserByUidAsync(user.UId, innerCt);
                return current is null ? null : await InitializeRememberedUserUnderLifecycleAsync(current, innerCt);
            }, ct);


    private async Task<Guid?> InitializeRememberedUserUnderLifecycleAsync(User user, CancellationToken ct)
    {
        if (_preparation is not null)
        {
            try { await _preparation.ReconcilePendingSecurityOperationsAsync(user.UId, ct); }
            catch (UnauthorizedAccessException) { return null; }
            // Key replacement may have cleared SavedKey; never unprotect the inventory's old key.
            var current = await _lookup.GetUserByUidAsync(user.UId, ct);
            if (current is null) return null;
            user = current;
        }
        var original = user.SavedKey;
        if (original is null)
            return null;

        var mode = RememberedKeyBlob.GetMode(original);
        if (mode == RememberedKeyMode.Unavailable)
            return null;

        var preferredMode = _rememberedKeyProtection?.GetPreferredMode() ?? RememberedKeyMode.Compatibility;
        if (mode == RememberedKeyMode.Compatibility && preferredMode == RememberedKeyMode.Unavailable)
            return null;

        var originalEpoch = user.KeyEpoch;
        byte[]? rawKey = null;
        EncryptionKey? key = null;
        try
        {
            try
            {
                rawKey = mode == RememberedKeyMode.Compatibility
                    ? _protector.Unprotect(original)
                    : _rememberedKeyProtection is null
                        ? null
                        : await _rememberedKeyProtection.UnprotectAsync(user, original, ct);
                if (rawKey is null)
                    return null;

                key = EncryptionKey.FromRaw(rawKey);
            }
            catch (KeyProtectorUnavailableException)
            {
                throw;
            }
            catch (Exception ex) when (ex is CryptographicException or ArgumentException)
            {
                if (rawKey is not null || ex is RememberedKeyInvalidException ||
                    _rememberedKeyProtection?.IsLegacyRecordInvalid(original, ex) == true)
                {
                    await DisableBrokenRememberMeAsync(user, original, ct);
                }
                return null;
            }

            // A legacy record on a capable device cannot open or merge the vault
            // until Android has authorized the replacement key operation.
            byte[]? migration = null;
            if (mode == RememberedKeyMode.Compatibility && preferredMode != RememberedKeyMode.Compatibility)
            {
                migration = await _rememberedKeyProtection!.ProtectAsync(user, preferredMode, rawKey, ct);
                if (migration is null)
                    return null;
            }

            try
            {
                using var localBundle = _preparation is not null && _postLogin is not null
                    ? await _preparation.TryPrepareLocalAsync(user, key, UserSyncKeyConfidence.RememberMe, ct: ct)
                    : null;
                if (localBundle is null)
                {
                    await _snapshotMerge.TryMergePendingAsync(user.UId, key, UserSyncKeyConfidence.RememberMe, ct);
                    if (_recoveryCoordinator is not null)
                    {
                        await _recoveryCoordinator.TryRecoverAsync(
                            user.UId,
                            key,
                            UserSyncKeyConfidence.RememberMe,
                            UserDataRecoveryTrigger.RememberMeStartup,
                            ct);
                    }
                    if (_garbageCollector is not null)
                    {
                        try
                        {
                            await _garbageCollector.CollectAsync(user.UId, key, ct);
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException)
                        {
                            // Remember Me unlock remains available when maintenance is conservatively blocked.
                        }
                    }
                }

                user = await _lookup.GetAndVerifyUserByUidAsync(user.UId, ct);
                using var bundle = localBundle ?? await _reader.GetAndVerifyUserDataBundleAsync(user, key, ct);
                try
                {
                    UserLoginIdentityMetadataUtil.Verify(user, bundle.GeneralUserData);
                    if (localBundle is null && _canonicalHealth is not null)
                    {
                        var health = await _canonicalHealth.VerifyAsync(
                            user, key, UserSyncKeyConfidence.RememberMe, recordFault: true, ct: ct);
                        if (health.State is not (UserDataVerificationState.Healthy or UserDataVerificationState.CheckpointMissing))
                            throw new UnauthorizedAccessException("The local account copy could not be verified.");
                    }

                    if (migration is not null &&
                        !await CommitUpgradeAsync(user, original, originalEpoch, migration, ct))
                    {
                        return null;
                    }

                    if (mode == RememberedKeyMode.DeviceCredential && preferredMode == RememberedKeyMode.Biometric)
                    {
                        var replacement = await _rememberedKeyProtection!.ProtectAsync(user, preferredMode, rawKey, ct);
                        if (replacement is not null &&
                            !await CommitUpgradeAsync(user, original, originalEpoch, replacement, ct))
                        {
                            return null;
                        }
                    }

                    if (_forkRecovery is not null && await _forkRecovery.CanAccessIndependentCanonicalAsync(user, ct))
                    {
                        if (_preparation is not null) await _preparation.EnsureAuthorizedAsync(user.UId, ct);
                        var readToken = _sessionIssuer is not null
                            ? _sessionIssuer.IssueAuthenticatedSession(user.UId, key, bundle) : _tokens.Issue(user.UId);
                        if (_sessionIssuer is null) _keys.SetUserKey(readToken, key);
                        return readToken;
                    }

                    UserDeviceLoginUtil.UpdateCurrentDeviceLastLoginDate(
                        bundle.UserDevicesData,
                        _identity.LocalDeviceId,
                        DateTimeOffset.UtcNow,
                        _versionClock.Next());
                    await _writer.UpdateUserDataBundleAsync(
                        bundle,
                        user,
                        key,
                        UserDataBlobKind.Devices,
                        true,
                        ct);

                    try
                    {
                        if (_preparation is not null)
                            await _preparation.EnsureAuthorizedAsync(user.UId, ct);
                        var token = _sessionIssuer is not null
                            ? _sessionIssuer.IssueAuthenticatedSession(user.UId, key, bundle)
                            : _tokens.Issue(user.UId);
                        if (_sessionIssuer is null)
                            _keys.SetUserKey(token, key);
                        if (localBundle is not null)
                            _postLogin!.DeferUntilInitialRead(user.UId, user.KeyEpoch, user.MembershipEpoch, token);
                        return token;
                    }
                    catch (Exception ex)
                    {
                        throw new MutationPartiallyCommittedException(
                            "The remembered-session state was committed, but the local session could not be initialized.",
                            innerException: ex);
                    }
                }
                catch
                {
                    bundle.Dispose();
                    throw;
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or
                                           CryptographicException or
                                           ArgumentException or
                                           InvalidDataIntegrityException or
                                           InvalidDataException or
                                           UserNotFoundException)
            {
                // A successfully unprotected key is independently trusted. If canonical recovery
                // lacks healthy evidence, preserve the key for a later candidate/startup retry.
                return null;
            }
        }
        finally
        {
            key?.Dispose();
            if (rawKey is not null)
                CryptographicOperations.ZeroMemory(rawKey);
        }
    }


    private async Task<bool> CommitUpgradeAsync(
        User user, byte[] original, long originalEpoch, byte[] replacement, CancellationToken ct)
    {
        if (_users is null || user.KeyEpoch != originalEpoch || user.SavedKey is null ||
            !user.SavedKey.AsSpan().SequenceEqual(original))
        {
            return false;
        }

        if (_preparation is not null)
            await _preparation.EnsureAuthorizedAsync(user.UId, ct);
        if (!await _users.TryReplaceSavedKeyAsync(user.UId, originalEpoch, original, replacement, ct))
            return false;

        user.SavedKey = replacement;
        RetireSavedKeyWhenReplaced(user, originalEpoch, RememberedKeyBlob.GetMode(original));
        return true;
    }


    private async Task DisableBrokenRememberMeAsync(User user, byte[] original, CancellationToken ct)
    {
        if (_users is null)
            return;

        bool cleared;
        try
        {
            cleared = await _users.TryReplaceSavedKeyAsync(user.UId, user.KeyEpoch, original, null, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The profile can be retried if local storage could not commit the removal.
            return;
        }

        if (!cleared)
            return;

        user.SavedKey = null;
        RetireSavedKeyWhenReplaced(user, user.KeyEpoch, RememberedKeyBlob.GetMode(original));
        CryptographicOperations.ZeroMemory(original);
        if (_rememberedKeyProtection is { } protection)
        {
            if (_unitOfWork is not null)
                _unitOfWork.RunAfterCommit(protection.ReportDisabled);
            else
                protection.ReportDisabled();
        }
    }


    public void RetireSavedKeyWhenReplaced(User user, long oldEpoch, RememberedKeyMode oldMode)
    {
        if (_rememberedKeyProtection is not { } protection ||
            oldMode is not (RememberedKeyMode.Biometric or RememberedKeyMode.DeviceCredential) ||
            (oldEpoch == user.KeyEpoch && oldMode == RememberedKeyBlob.GetMode(user.SavedKey)))
        {
            return;
        }

        var userId = user.UId;
        if (_unitOfWork is not null)
            _unitOfWork.RunAfterCommit(() => protection.Retire(userId, oldEpoch, oldMode));
        else
            protection.Retire(userId, oldEpoch, oldMode);
    }
}
