using PasswordManagerLocal.Windows.Agent.Background;

namespace PasswordManagerLocal.Windows.Agent.Abstractions.Background;

public interface IWindowsStartupRegistration
{
    Task<WindowsStartupRegistrationSnapshot> ReadAsync(
        CancellationToken cancellationToken = default);


    Task RegisterAsync(CancellationToken cancellationToken = default);


    // Unpackaged builds repair their Run entry. Packaged builds only inspect the
    // task here; enabling a disabled task requires an interactive settings action.
    Task RestoreAtStartupAsync(CancellationToken cancellationToken = default) =>
        RegisterAsync(cancellationToken);


    Task UnregisterAsync(CancellationToken cancellationToken = default);


    Task RestoreAsync(
        WindowsStartupRegistrationSnapshot snapshot,
        CancellationToken cancellationToken = default);
}
