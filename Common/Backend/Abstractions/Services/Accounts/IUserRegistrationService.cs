using PasswordManagerLocal.Common.Contracts.Requests.Accounts;



namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;

public interface IUserRegistrationService
{
    Task<Guid> RegisterAsync(RegistrationRequest request, CancellationToken ct = default);
}
