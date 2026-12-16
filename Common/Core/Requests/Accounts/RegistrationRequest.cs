using static PasswordManagerLocal.Common.Core.Validation.DataValidation;
using PasswordManagerLocal.Common.Core.Validation;

namespace PasswordManagerLocal.Common.Core.Requests.Accounts;

public sealed class RegistrationRequest
{
    public string Username { get; set; } = string.Empty;
    public byte[] Password { get; set; } = [];
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public bool RememberMe { get; set; } = false;




    public bool Validate(out List<string> errors)
    {
        errors = new List<string>();

        if (!IsValidOptionalEmail(Email))
            errors.Add("Email");

        if (!IsValidUsername(Username))
            errors.Add(RegistrationValidationErrors.UsernameInvalid);

        if (!IsValidFirstName(FirstName))
            errors.Add($"FirstName");

        if (!IsValidOptionalLastName(LastName))
            errors.Add($"LastName");

        if (Password is null || !IsValidPassword(Password))
            errors.Add("Password");

        return errors.Count == 0;
    }
}
