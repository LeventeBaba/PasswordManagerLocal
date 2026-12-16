namespace PasswordManagerLocal.Windows.IPC.Abstractions.Transport;

public interface IWindowsIpcConnectionListener
{
    Task<IWindowsIpcConnection> AcceptAsync(CancellationToken cancellationToken = default);
}
