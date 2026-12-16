namespace PasswordManagerLocal.Common.Frontend.Abstractions.Theming;

public interface IAppThemeDispatcher
{
    Task InvokeAsync(Action operation, CancellationToken cancellationToken = default);
}
