using PasswordManagerLocal.Common.Contracts.Requests.Tags;



namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Vault;

public interface IUserPasswordTagService
{
    Task AddPasswordTagAsync(Guid token, NewPasswordTagRequest request, CancellationToken ct = default);


    Task DeletePasswordTagAsync(Guid token, Guid passwordTagId, CancellationToken ct = default);


    Task ExportPasswordTagsToUserAsync(Guid sourceToken, ExportPasswordTagsToUserRequest request, CancellationToken ct = default);


    Task UpdatePasswordTagAsync(Guid token, UpdatePasswordTagRequest request, CancellationToken ct = default);
}
