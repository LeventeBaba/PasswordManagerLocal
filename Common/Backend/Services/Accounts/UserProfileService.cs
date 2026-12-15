using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Models.Encrypted;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Vault;
using System.Security.Cryptography;
using System.Text;
using PasswordManagerLocal.Common.Contracts.Exceptions;
using PasswordManagerLocal.Common.Contracts.Requests.Accounts;
using PasswordManagerLocal.Common.Contracts.Responses;
using static PasswordManagerLocal.Common.Contracts.Validation.DataValidation;

namespace PasswordManagerLocal.Common.Backend.Services.Accounts;

public class UserProfileService : IUserProfileService
{
    private readonly IUserLookupService _lookup;
    private readonly IUserDataReaderService _reader;
    private readonly IUserDataWriterService _writer;
    private readonly IUserSessionService _sessions;
    private readonly IUserDeletionService _deletion;
    private readonly ICredentialVerificationService _authService;
    private readonly ISyncVersionClockService _versionClock;

    public UserProfileService(
        IUserLookupService lookup,
        IUserDataReaderService reader,
        IUserDataWriterService writer,
        IUserSessionService sessions,
        IUserDeletionService deletion,
        ICredentialVerificationService authService,
        ISyncVersionClockService versionClock)
    {
        _lookup = lookup;
        _reader = reader;
        _writer = writer;
        _sessions = sessions;
        _deletion = deletion;
        _authService = authService;
        _versionClock = versionClock;
    }




    public async Task<UserProfileInfoResponse> GetUserProfileInfoAsync(Guid token, CancellationToken ct = default)
    {
        var user = await _lookup.GetAndVerifyUserAsync(token, ct);
        using var bundle = await _reader.GetLoadAndVerifyUserDataBundleAsync(token, ct, user);
        return EndpointResponseMapper.ToUserProfileInfoResponse(
            bundle.UserData,
            bundle.GeneralUserData,
            user.SavedKey is not null);
    }


    public async Task DeleteUserAccountAsync(Guid token, byte[] password, CancellationToken ct = default)
    {
        if (!IsValidPassword(password))
            throw new InvalidInputException();

        var user = await _lookup.GetAndVerifyUserAsync(token, ct);

        if (!_authService.IsPasswordValid(token, password, user.PasswordSalt))
            throw new InvalidInputException();

        await _deletion.DeleteUserAsync(user, true, ct);
    }


    public Task ChangeUsernameAsync(Guid token, string newUsername, CancellationToken ct = default)
    {
        if (!IsValidUsername(newUsername))
            throw new InvalidInputException();

        var userId = _sessions.GetUidFromToken(token);
        return _writer.ExecuteMutationAsync(
            token,
            innerCt => ChangeUsernameUnderLifecycleAsync(token, userId, newUsername, innerCt),
            ct);
    }


    private async Task ChangeUsernameUnderLifecycleAsync(
        Guid token,
        Guid expectedUserId,
        string newUsername,
        CancellationToken ct)
    {
        var user = await _lookup.GetAndVerifyUserAsync(token, ct);
        if (user.UId != expectedUserId)
            throw new InvalidTokenException();

        using var bundle = await _reader.GetLoadAndVerifyUserDataBundleAsync(token, ct, user);
        var usernameBytes = Encoding.UTF8.GetBytes(newUsername);

        try
        {
            var resolution = await _lookup.ResolveUsernameAsync(usernameBytes, ct);
            if (resolution.State == UserLoginIdentityMatchState.Matched && resolution.UserId != user.UId)
                throw new InvalidInputException();
            if (resolution.State is not UserLoginIdentityMatchState.NotFound and not UserLoginIdentityMatchState.Matched)
                throw new InvalidInputException();

            bundle.GeneralUserData.Username = newUsername;
            bundle.GeneralUserData.LastUpdatedAt = DateTime.UtcNow;
            bundle.GeneralUserData.Version = _versionClock.Next();

            CryptographicOperations.ZeroMemory(user.UsernameSalt);
            CryptographicOperations.ZeroMemory(user.UsernameHash);
            user.UsernameSalt = Hashing.GenerateSalt();
            user.UsernameHash = Hashing.SHA256Hash(usernameBytes, user.UsernameSalt);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(usernameBytes);
        }

        using var key = _sessions.GetEncryptionKeyFromToken(token);
        await _writer.UpdateUserDataBundleAsync(bundle, user, key, UserDataBlobKind.General, true, ct);
    }


    public Task UpdateUserProfileInfoAsync(UpdateUserProfileRequest request, CancellationToken ct = default)
    {
        return _writer.ExecuteMutationAsync(request.Token, async ct =>
        {
            if (!request.Validate(out var errors))
                throw new InvalidInputException(errors);

            using var bundle = await _reader.GetLoadAndVerifyUserDataBundleAsync(request.Token, ct);

            if (request.NewEamil is { } email)
                bundle.GeneralUserData.Email = string.IsNullOrWhiteSpace(email) ? string.Empty : email;

            if (request.newFirstName is not null)
                bundle.GeneralUserData.FirstName = request.newFirstName;

            if (request.NewLastName is { } lastName)
                bundle.GeneralUserData.LastName = string.IsNullOrWhiteSpace(lastName) ? string.Empty : lastName;

            bundle.GeneralUserData.LastUpdatedAt = DateTime.UtcNow;
            bundle.GeneralUserData.Version = _versionClock.Next();

            await _writer.UpdateUserDataBundleAsync(bundle, request.Token, UserDataBlobKind.General, true, ct);

        }, ct);
    }
}
