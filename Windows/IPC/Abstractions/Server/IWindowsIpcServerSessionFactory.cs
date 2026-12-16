using PasswordManagerLocal.Windows.IPC.Transport;

namespace PasswordManagerLocal.Windows.IPC.Abstractions.Server;

public interface IWindowsIpcServerSessionFactory
{
    IWindowsIpcServerSession Create(IWindowsIpcConnection connection);
}
