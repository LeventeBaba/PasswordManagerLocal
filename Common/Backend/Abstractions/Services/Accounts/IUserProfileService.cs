using PasswordManagerLocal.Common.Core.Requests.Accounts;
using PasswordManagerLocal.Common.Core.Responses;



namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;

public interface IUserProfileService
{
    Task<UserProfileInfoResponse> GetUserProfileInfoAsync(Guid token, CancellationToken ct = default);


    Task DeleteUserAccountAsync(Guid token, byte[] password, CancellationToken ct = default);


    Task ChangeUsernameAsync(Guid token, string newUsername, CancellationToken ct = default);


    Task UpdateUserProfileInfoAsync(UpdateUserProfileRequest request, CancellationToken ct = default);
}