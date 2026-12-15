using PasswordManagerLocal.Common.Contracts.Requests.Passwords;
using PasswordManagerLocal.Common.Contracts.Responses.Vault;



namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Vault;

public interface IUserPasswordsService
{
    Task<SavedPasswordsResponse> GetSavedPasswordsAsync(Guid token, CancellationToken ct = default);


    Task AddNewPasswordAsync(Guid token, NewPasswordRequest request, CancellationToken ct = default);


    Task RemovePasswordsAsync(Guid token, IReadOnlyList<Guid> passwordIds, CancellationToken ct = default);


    Task<byte[]> GetUnsecurePasswordAsync(Guid token, Guid passwordId, CancellationToken ct = default);


    Task UpdatePasswordAsync(Guid token, UpdatePasswordRequest request, CancellationToken ct = default);


    Task ExportPasswordsToUserAsync(Guid sourceToken, ExportPasswordsToUserRequest request, CancellationToken ct = default);
}
