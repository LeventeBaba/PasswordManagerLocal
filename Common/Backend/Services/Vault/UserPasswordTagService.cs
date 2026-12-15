using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Internal.Vault;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Vault;
using PasswordManagerLocal.Common.Contracts.Requests.Tags;

namespace PasswordManagerLocal.Common.Backend.Services.Vault;

public sealed class UserPasswordTagService : IUserPasswordTagService
{
    private readonly UserVaultMutations _mutations;
    private readonly IPasswordTagService _passwordTagService;

    public UserPasswordTagService(
        IUserSessionService sessions,
        IUserDataReaderService reader,
        IUserDataWriterService writer,
        IPasswordTagService passwordTagService)
    {
        _mutations = new UserVaultMutations(sessions, reader, writer);
        _passwordTagService = passwordTagService;
    }




    public Task AddPasswordTagAsync(Guid token, NewPasswordTagRequest request, CancellationToken ct = default) =>
        _mutations.EditAsync(token, data => _passwordTagService.AddPasswordTag(request, data), ct);


    public Task DeletePasswordTagAsync(Guid token, Guid passwordTagId, CancellationToken ct = default) =>
        _mutations.EditAsync(token, data => _passwordTagService.DeletePasswordTag(passwordTagId, data), ct);


    public Task ExportPasswordTagsToUserAsync(
        Guid sourceToken,
        ExportPasswordTagsToUserRequest request,
        CancellationToken ct = default) =>
        _mutations.ExportAsync(
            sourceToken,
            request.TargetToken,
            request.Validate,
            () => request.PasswordTagIds!,
            (tagIds, source, target) =>
            {
                _passwordTagService.ExportPasswordTags(tagIds, source, target);
                return Task.CompletedTask;
            },
            request.DeleteOriginal ? (tagIds, data) =>
            {
                foreach (var tagId in tagIds)
                    _passwordTagService.DeletePasswordTag(tagId, data);
            } : null,
            "The password-tag export was committed to the target profile, but source cleanup did not complete.",
            ct);


    public Task UpdatePasswordTagAsync(Guid token, UpdatePasswordTagRequest request, CancellationToken ct = default) =>
        _mutations.EditAsync(token, data => _passwordTagService.UpdatePasswordTag(request, data), ct);
}
