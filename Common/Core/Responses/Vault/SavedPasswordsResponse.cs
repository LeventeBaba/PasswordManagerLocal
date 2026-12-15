
namespace PasswordManagerLocal.Common.Core.Responses.Vault;

public sealed class SavedPasswordsResponse
{
    public IReadOnlyList<PasswordInfoResponse> Passwords { get; set; } = [];
    public IReadOnlyList<CustomUserColorInfoResponse> CustomColors { get; set; } = [];
    public IReadOnlyList<PasswordTagInfoResponse> Tags { get; set; } = [];
}
