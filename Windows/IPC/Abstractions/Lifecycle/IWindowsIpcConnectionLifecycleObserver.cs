namespace PasswordManagerLocal.Windows.IPC.Abstractions.Lifecycle;

public interface IWindowsIpcConnectionLifecycleObserver
{
    ValueTask OnConnectionLifecycleChangedAsync(
        IpcConnectionLifecycleNotification notification,
        CancellationToken cancellationToken = default);
}
