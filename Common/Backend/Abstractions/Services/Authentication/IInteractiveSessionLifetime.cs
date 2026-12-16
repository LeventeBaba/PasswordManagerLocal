namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;

public interface IInteractiveSessionLifetime
{
    CancellationToken CurrentLifetime { get; }
}
