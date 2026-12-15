using PasswordManagerLocal.Common.Contracts.Requests.Authentication;


namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;

public interface IMasterPasswordRotationService
{
    Task ChangeMasterPasswordAsync(MasterPasswordChangeRequest request, CancellationToken ct = default);
}
