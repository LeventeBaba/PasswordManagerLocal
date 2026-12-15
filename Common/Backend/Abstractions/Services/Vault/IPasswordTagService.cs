using PasswordManagerLocal.Common.Backend.Models.Encrypted;
using PasswordManagerLocal.Common.Contracts.Requests.Tags;
using PasswordManagerLocal.Common.Contracts.Responses.Vault;

namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Vault;

public interface IPasswordTagService
{
    IReadOnlyList<PasswordTagInfoResponse> ConvertToPasswordTagInfoResponses(UserPasswordsData passwords);


    void AddPasswordTag(NewPasswordTagRequest request, UserPasswordsData passwords);


    void DeletePasswordTag(Guid passwordTagId, UserPasswordsData passwords);


    void ExportPasswordTags(IReadOnlyList<Guid> passwordTagIds, UserPasswordsData sourcePasswords, UserPasswordsData targetPasswords);


    void UpdatePasswordTag(UpdatePasswordTagRequest request, UserPasswordsData passwords);


    PasswordTag GetAndVerifyPasswordTagById(Guid passwordTagId, UserPasswordsData passwords);
}
