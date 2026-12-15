using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Internal.Vault;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Vault;
using PasswordManagerLocal.Common.Contracts.Requests.Passwords;
using PasswordManagerLocal.Common.Contracts.Responses.Vault;

namespace PasswordManagerLocal.Common.Backend.Services.Vault;

public sealed class UserPasswordsService : IUserPasswordsService
{
    private readonly IUserSessionService _sessions;
    private readonly IUserDataReaderService _reader;
    private readonly UserVaultMutations _mutations;
    private readonly IPasswordService _passwordService;
    private readonly ICustomUserColorService _customUserColorService;
    private readonly IPasswordTagService _passwordTagService;
    private readonly IUserPostLoginWorkScheduler? _postLogin;

    public UserPasswordsService(
        IUserSessionService sessions,
        IUserDataReaderService reader,
        IUserDataWriterService writer,
        IPasswordService passwordService,
        ICustomUserColorService customUserColorService,
        IPasswordTagService passwordTagService,
        IUserPostLoginWorkScheduler? postLogin = null)
    {
        _sessions = sessions;
        _reader = reader;
        _mutations = new UserVaultMutations(sessions, reader, writer);
        _passwordService = passwordService;
        _customUserColorService = customUserColorService;
        _passwordTagService = passwordTagService;
        _postLogin = postLogin;
    }




    public async Task<SavedPasswordsResponse> GetSavedPasswordsAsync(Guid token, CancellationToken ct = default)
    {
        using var bundle = await _reader.GetLoadAndVerifyUserDataBundleAsync(token, ct);
        var response = new SavedPasswordsResponse
        {
            Passwords = _passwordService.ConvertToPasswordInfoResponses(bundle.UserPasswordsData),
            CustomColors = _customUserColorService.ConvertToCustomUserColorInfoResponses(bundle.UserPasswordsData),
            Tags = _passwordTagService.ConvertToPasswordTagInfoResponses(bundle.UserPasswordsData)
        };
        // Do not let reconciliation acquire the lifecycle lock ahead of the initial list projection.
        _postLogin?.ReleaseInitialRead(_sessions.GetUidFromToken(token), token);
        return response;
    }


    public Task AddNewPasswordAsync(Guid token, NewPasswordRequest request, CancellationToken ct = default) =>
        _mutations.EditAsync(token, editAsync: data => _passwordService.AddNewPassword(request, data), ct);


    public Task RemovePasswordsAsync(Guid token, IReadOnlyList<Guid> passwordIds, CancellationToken ct = default) =>
        _mutations.DeleteAsync(token, passwordIds, _passwordService.RemovePasswords, ct);


    public async Task<byte[]> GetUnsecurePasswordAsync(Guid token, Guid passwordId, CancellationToken ct = default)
    {
        using var bundle = await _reader.GetLoadAndVerifyUserDataBundleAsync(token, ct);
        return await _passwordService.GetUnsecurePasswordAsync(passwordId, bundle.UserPasswordsData);
    }


    public Task UpdatePasswordAsync(Guid token, UpdatePasswordRequest request, CancellationToken ct = default) =>
        _mutations.EditAsync(token, editAsync: data => _passwordService.UpdatePasswordAsync(request, data), ct);


    public Task ExportPasswordsToUserAsync(
        Guid sourceToken,
        ExportPasswordsToUserRequest request,
        CancellationToken ct = default) =>
        _mutations.ExportAsync(
            sourceToken,
            request.TargetToken,
            request.Validate,
            () => request.PasswordIds!,
            _passwordService.ExportPasswordsAsync,
            request.DeleteOriginal ? _passwordService.RemovePasswords : null,
            "The password export was committed to the target profile, but source cleanup did not complete.",
            ct);
}
