using PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;

namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;

public interface IAuthService :
    IUserRegistrationService,
    IUserLoginService,
    IAuthSessionService,
    IMasterPasswordRotationService,
    ICredentialVerificationService
{
}
