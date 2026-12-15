using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Models.Encrypted;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Utils;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Recovery;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Vault;
using PasswordManagerLocal.Common.Backend.Internal.Serialization;
using PasswordManagerLocal.Common.Backend.Internal.Vault;
using PasswordManagerLocal.Common.Backend.Sync.Versioning;
using PasswordManagerLocal.Common.Contracts.Exceptions;
using static PasswordManagerLocal.Common.Backend.Internal.Serialization.DataCodec;

namespace PasswordManagerLocal.Common.Backend.Services.Vault;

/// <summary>
/// Decrypts, verifies, and caches user-data aggregates for authenticated callers.
/// </summary>
public sealed class UserDataReaderService : IUserDataReaderService
{
    private readonly IInteractiveUserDataStateAccessor _interactiveState;
    private readonly IUserLookupService _users;
    private readonly IUserDataBundleIntegrityService _integrity;
    private readonly ISyncVersionClockService _versionClock;

    public UserDataReaderService(
        IInteractiveUserDataStateAccessor interactiveState,
        IUserLookupService users,
        IUserDataBundleIntegrityService integrity,
        ISyncVersionClockService versionClock)
    {
        _interactiveState = interactiveState;
        _users = users;
        _integrity = integrity;
        _versionClock = versionClock;
    }




    public async Task<UserDataBundle> GetAndVerifyUserDataBundleAsync(User user, EncryptionKey key, CancellationToken ct = default)
    {
        var userData = await DecryptUserDataAsync(user, key, ct);
        try
        {
            _integrity.VerifyUserData(userData);
        }
        catch
        {
            userData.Dispose();
            throw;
        }

        var generalTask = DecryptAndVerifyGeneralUserDataAsync(user, userData, ct);
        var passwordsTask = DecryptAndVerifyUserPasswordsDataAsync(user, userData, ct);
        var devicesTask = DecryptAndVerifyUserDevicesDataAsync(user, userData, ct);

        try
        {
            await Task.WhenAll(generalTask, passwordsTask, devicesTask);

            var bundle = new UserDataBundle
            {
                CanonicalGeneration = UserDataGeneration.Capture(user),
                UserData = userData,
                GeneralUserData = await generalTask,
                UserPasswordsData = await passwordsTask,
                UserDevicesData = await devicesTask
            };

            _integrity.VerifyBundleLinks(bundle);
            _versionClock.Observe(SyncVersionStampTraversal.Enumerate(bundle));
            return bundle;
        }
        catch
        {
            DisposeCompletedTaskResult(generalTask);
            DisposeCompletedTaskResult(passwordsTask);
            DisposeCompletedTaskResult(devicesTask);
            userData.Dispose();
            throw;
        }
    }


    public async Task<UserDataBundle> GetAndVerifyUserDataBundleAsync(User user, Guid token, CancellationToken ct = default)
    {
        using var key = _interactiveState.GetEncryptionKeyFromToken(token);
        var bundle = await GetAndVerifyUserDataBundleAsync(user, key, ct);
        return bundle;
    }


    public bool TryGetAndVerifyUserDataBundleFromCache(Guid token, out UserDataBundle? bundle)
    {
        if (_interactiveState.TryGetUserDataBundle(token, out var foundBundle) && foundBundle is not null)
        {
            try
            {
                _integrity.VerifyUntrustedBundle(foundBundle);
                _versionClock.Observe(SyncVersionStampTraversal.Enumerate(foundBundle));
                bundle = foundBundle;
                return true;
            }
            catch
            {
                foundBundle.Dispose();
                throw;
            }
        }

        bundle = null;
        return false;
    }


    public async Task<UserDataBundle> GetLoadAndVerifyUserDataBundleAsync(Guid token, CancellationToken ct = default, User? user = null)
    {
        var userId = _interactiveState.GetUserIdFromToken(token);
        user ??= await _users.GetAndVerifyUserAsync(token, ct);
        if (user.UId != userId)
            throw new InvalidTokenException();
        user.VerifyIntegrity();
        ct.ThrowIfCancellationRequested();

        // Session issuance already verified this exact committed encrypted generation.
        // Cache entries are independent clones and never authorize a stale canonical read.
        if (TryGetAndVerifyUserDataBundleFromCache(token, out var cached) && cached is not null)
        {
            var generation = UserDataGeneration.Capture(user);
            try
            {
                if (cached.CanonicalGeneration is not null &&
                    cached.CanonicalGeneration.AsSpan().SequenceEqual(generation))
                    return cached;
            }
            finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(generation); }
            cached.Dispose();
        }
        return await GetAndVerifyUserDataBundleAsync(user, token, ct);
    }


    private async Task<UserData> DecryptUserDataAsync(User user, EncryptionKey key, CancellationToken ct)
    {
        var userData = await DecryptDecompressDeserializeAsync(
            user.EncryptedPayload,
            key,
            BackendJsonSerializerContext.Default.UserData,
            ct: ct);
        if (userData is null)
            throw new UnauthorizedAccessException();

        return userData;
    }


    private Task<GeneralUserData> DecryptAndVerifyGeneralUserDataAsync(User user, UserData userData, CancellationToken ct) =>
        UserDataBlobCodec.DecryptAndVerifyChildAsync(
            user.EncryptedGeneralUserDataPayload,
            userData.GeneralUserDataKey,
            BackendJsonSerializerContext.Default.GeneralUserData,
            _integrity.VerifyGeneralUserData,
            ct);


    private Task<UserPasswordsData> DecryptAndVerifyUserPasswordsDataAsync(User user, UserData userData, CancellationToken ct) =>
        UserDataBlobCodec.DecryptAndVerifyChildAsync(
            user.EncryptedUserPasswordsDataPayload,
            userData.UserPasswordsDataKey,
            BackendJsonSerializerContext.Default.UserPasswordsData,
            _integrity.VerifyUserPasswordsData,
            ct);


    private Task<UserDevicesData> DecryptAndVerifyUserDevicesDataAsync(User user, UserData userData, CancellationToken ct) =>
        UserDataBlobCodec.DecryptAndVerifyChildAsync(
            user.EncryptedUserDevicesDataPayload,
            userData.UserDevicesDataKey,
            BackendJsonSerializerContext.Default.UserDevicesData,
            _integrity.VerifyUserDevicesData,
            ct);


    private void DisposeCompletedTaskResult<T>(Task<T> task) where T : IDisposable
    {
        if (task.Status == TaskStatus.RanToCompletion)
            task.Result.Dispose();
    }
}
