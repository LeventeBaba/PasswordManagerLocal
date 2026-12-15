using PasswordManagerLocal.Windows.Ipc.Transport;

namespace PasswordManagerLocal.Windows.Ipc.Server.Sessions;

internal sealed class NotificationTarget(IpcChangeNotificationQueue queue)
{
    public IpcChangeNotificationQueue Queue { get; } = queue;
    public bool Enabled { get; set; }
}
