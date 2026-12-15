using PasswordManagerLocal.Common.Backend.Models.Encrypted;
using PasswordManagerLocal.Common.Core.Requests.Colors;
using PasswordManagerLocal.Common.Core.Responses.Vault;

namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Vault;

public interface ICustomUserColorService
{
    IReadOnlyList<CustomUserColorInfoResponse> ConvertToCustomUserColorInfoResponses(UserPasswordsData passwords);


    void AddCustomUserColor(NewCustomUserColorRequest request, UserPasswordsData passwords);


    void AddCustomUserColors(IReadOnlyList<NewCustomUserColorRequest> requests, UserPasswordsData passwords);


    void DeleteCustomUserColors(IReadOnlyList<Guid> customUserColorIds, UserPasswordsData passwords);


    void ExportCustomUserColors(IReadOnlyList<Guid> customUserColorIds, UserPasswordsData sourcePasswords, UserPasswordsData targetPasswords);


    void UpdateCustomUserColor(UpdateCustomUserColorRequest request, UserPasswordsData passwords);


    CustomUserColor GetAndVerifyCustomUserColorById(Guid customUserColorId, UserPasswordsData passwords);
}
