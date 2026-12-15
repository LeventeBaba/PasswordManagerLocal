using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using PasswordManagerLocal.Common.Backend.Abstractions.Notifications;
using PasswordManagerLocal.Common.Backend.Diagnostics;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Models.Encrypted;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Vault;
using PasswordManagerLocal.Common.Contracts.Models.Notifications;
using PasswordManagerLocal.Common.Contracts.Exceptions;
using PasswordManagerLocal.Common.Contracts.Responses;

namespace PasswordManagerLocal.Common.Backend.Services.Authentication;

public sealed class AuthSessionService : IAuthSessionService, IAuthenticatedSessionIssuer
{
    private readonly IUserRepository _users;
    private readonly IUserLifecycleCoordinator _lifecycle;
    private readonly IUserDataReaderService _userDataReader;
    private readonly ITokenService _tokens;
    private readonly IDataCachingService _cache;
    private readonly IKeyVaultService _keys;
    private readonly IBackendChangePublisher? _changePublisher;

    private readonly IUserPostLoginWorkScheduler? _postLogin;
    private readonly ICriticalControlIngressStore? _ingress;

    public AuthSessionService(
        IUserDataReaderService userDataReader,
        ITokenService tokens,
        IDataCachingService cache,
        IKeyVaultService keys,
        IUserRepository users,
        IUserLifecycleCoordinator lifecycle,
        IBackendChangePublisher? changePublisher = null,
        IUserPostLoginWorkScheduler? postLogin = null, ICriticalControlIngressStore? ingress = null)
    {
        _postLogin = postLogin;
        _ingress = ingress;
        _userDataReader = userDataReader;
        _tokens = tokens;
        _cache = cache;
        _keys = keys;
        _users = users;
        _lifecycle = lifecycle;
        _changePublisher = changePublisher;
    }




    public Guid IssueAuthenticatedSession(Guid userId, EncryptionKey key, UserDataBundle bundle)
    {
        var token = _tokens.Issue(userId);
        _keys.SetUserKey(token, key);
        _cache.SetUserDataBundle(token, bundle);
        _changePublisher?.Publish(FrontendChangeScope.AuthenticationSessions, userId);
        return token;
    }


    public Task<Guid> RenewSessionAsync(Guid token, CancellationToken ct = default)
    {
        if (!_tokens.TryGetUid(token, out var uid))
            throw new InvalidTokenException();

        _ingress?.ThrowIfSuspended(uid);

        if (!_keys.TryGetEncryptionKey(token, out var key))
        {
            InvalidateToken(token, AuthSessionInvalidationReason.Expired);
            throw new InvalidTokenException();
        }

        try
        {
            var newToken = _tokens.Issue(uid);
            _keys.SetUserKey(newToken, key);

            if (_cache.TryGetUserDataBundle(token, out var bundle) && bundle is not null)
            {
                using (bundle)
                {
                    _cache.SetUserDataBundle(newToken, bundle);
                }
            }

            var invalidated = InvalidateToken(token, AuthSessionInvalidationReason.LoggedOut);
            if (invalidated)
                PublishSessionChange(uid);
            return Task.FromResult(newToken);
        }
        finally
        {
            key.Dispose();
        }
    }


    public void Logout(Guid token)
    {
        if (!_tokens.TryGetUid(token, out var userId))
            throw new InvalidTokenException();

        if (InvalidateToken(token, AuthSessionInvalidationReason.LoggedOut))
            PublishSessionChange(userId);
    }


    public void LogoutUser(Guid uid) =>
        LogoutUser(uid, AuthSessionInvalidationReason.LoggedOut);


    public void LogoutUser(Guid uid, AuthSessionInvalidationReason reason)
    {
        var changed = false;
        foreach (var token in _tokens.ListTokensByUid(uid))
            changed |= InvalidateToken(token, reason);

        if (changed)
            PublishSessionChange(uid);
    }


    public AuthSessionStatusResponse GetSessionStatus(Guid token)
    {
        if (_tokens.TryGetUid(token, out _) && _tokens.TryGetExpiresAtUtc(token, out var expiresAtUtc))
        {
            return new AuthSessionStatusResponse
            {
                IsAuthenticated = true,
                InvalidationReason = AuthSessionInvalidationReason.None,
                ExpiresAtUtc = expiresAtUtc
            };
        }

        var reason = _tokens.TryGetInvalidationReason(token, out var foundReason)
            ? foundReason
            : AuthSessionInvalidationReason.Expired;

        return new AuthSessionStatusResponse
        {
            IsAuthenticated = false,
            InvalidationReason = reason
        };
    }


    public Task RefreshSyncedUserSessionsAsync(User user, CancellationToken ct = default) =>
        _lifecycle.ExecuteAsync(user.UId, async innerCt =>
        {
            // Reload the latest committed generation for a delayed refresh.
            // Reading, decrypting and installing the bundle share the mutation lock.
            var current = await _users.GetDetachedByIdAsync(user.UId, innerCt);
            if (current is not null) await RefreshCurrentSessionsAsync(current, innerCt);
        }, ct);


    private async Task RefreshCurrentSessionsAsync(User user, CancellationToken ct)
    {
        var invalidatedAny = false;
        try
        {
            foreach (var token in _tokens.ListTokensByUid(user.UId))
            {
                if (!_keys.TryGetEncryptionKey(token, out var key))
                {
                    invalidatedAny |= InvalidateToken(token, AuthSessionInvalidationReason.Expired);
                    continue;
                }

                try
                {
                    using var bundle = await _userDataReader.GetAndVerifyUserDataBundleAsync(user, key, ct);
                    _cache.SetUserDataBundle(token, bundle);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex) when (ex is PasswordManagerLocal.Common.Contracts.Exceptions.InvalidDataIntegrityException or
                    InvalidDataException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
                {
                    BackendDebugLog.Warning($"Session verification failed. User={user.UId}, Failure={ex.GetType().Name}.", category: "Authentication");
                    invalidatedAny |= InvalidateToken(token, AuthSessionInvalidationReason.LocalDataVerificationFailed);
                }
                catch (Exception ex)
                {
                    // A local I/O/service failure is not proof that the password or vault changed.
                    _cache.InvalidateToken(token);
                    BackendDebugLog.Warning($"Session refresh deferred. User={user.UId}, Failure={ex.GetType().Name}.", category: "Authentication");
                }
                finally
                {
                    key.Dispose();
                }
            }
        }
        finally
        {
            if (invalidatedAny)
                PublishSessionChange(user.UId);
        }
    }


    private bool InvalidateToken(Guid token, AuthSessionInvalidationReason reason)
    {
        var wasActive = _tokens.TryGetUid(token, out _);
        _postLogin?.CancelToken(token);
        _cache.InvalidateToken(token);
        _keys.InvalidateToken(token);
        _tokens.Revoke(token, reason);
        return wasActive;
    }


    private void PublishSessionChange(Guid userId) =>
        _changePublisher?.Publish(FrontendChangeScope.AuthenticationSessions, userId);
}
