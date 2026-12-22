using System.Text.Json.Serialization;
using static PasswordManagerLocal.Common.Core.Validation.DataValidation;

namespace PasswordManagerLocal.Common.Core.Requests.Authentication;

public sealed class LoginRequest
{
    public string Username { get; set; } = string.Empty;
    public byte[] Password { get; set; } = [];
    public bool RememberMe { get; set; } = false;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseSingleUserMode { get; set; }


    public bool Validate() => IsValidPassword(Password) &&
        (UseSingleUserMode ? Username == string.Empty : IsValidUsername(Username));
}
