using PasswordManagerLocal.Common.Contracts.Requests.Authentication;


namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;

public interface IUserLoginService
{
    Task<Guid> LoginAsync(LoginRequest request, CancellationToken ct = default);
}
