using PasswordManagerLocal.Windows.IPC.Transport;

namespace PasswordManagerLocal.Windows.IPC.Server.Sessions;

internal sealed class NotificationTarget(IpcChangeNotificationQueue queue)
{
    public IpcChangeNotificationQueue Queue { get; } = queue;
    public bool Enabled { get; set; }
}
