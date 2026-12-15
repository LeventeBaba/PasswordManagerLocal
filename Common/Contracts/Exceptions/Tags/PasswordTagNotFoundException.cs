namespace PasswordManagerLocal.Common.Contracts.Exceptions.Tags;

public sealed class PasswordTagNotFoundException : Exception
{
    public Guid PasswordTagId { get; }

    public PasswordTagNotFoundException(Guid passwordTagId)
        : base($"Password tag was not found: {passwordTagId}")
    {
        PasswordTagId = passwordTagId;
    }
}
