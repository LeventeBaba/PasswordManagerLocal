namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;

public interface IInteractiveSensitiveStateResetter
{
    Task ResetAsync(CancellationToken cancellationToken = default);
}
