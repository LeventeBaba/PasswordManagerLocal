using static PasswordManagerLocal.Common.Contracts.Validation.DataValidation;

namespace PasswordManagerLocal.Common.Contracts.Requests.Accounts;

public sealed class  UpdateUserProfileRequest
{
    public required Guid Token { get; set; }
    // Null leaves a field unchanged. A blank email or last name clears that field.
    public string? NewEamil { get; set; } = null;
    public string? newFirstName { get; set; } = null;
    public string? NewLastName { get; set; } = null;


    public bool Validate(out List<string> errors)
    {
        errors = new List<string>();

        if (Token == Guid.Empty)
            errors.Add("Token");

        if (NewEamil is null && newFirstName is null && NewLastName is null)
            errors.Add("NoDataUpdate");

        if (!IsValidOptionalEmail(NewEamil))
            errors.Add("Email");

        if (newFirstName is { } firstName && !IsValidFirstName(firstName))
            errors.Add("FirstName");

        if (!IsValidOptionalLastName(NewLastName))
            errors.Add("LastName");

        return errors.Count == 0;
    }
}
