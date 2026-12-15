namespace PasswordManagerLocal.Windows.Tests.IPC.ClientServer;

internal sealed class RegistryNotificationSelector(
    WindowsIpcNotificationSessionRegistry registry) : IWindowsIpcChangeNotificationUserSelector
{
    public Task<bool> SetUserFilterAsync(
        Guid connectionId,
        Guid? userId,
        bool enabled,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (userId == Guid.Empty || !registry.HasTarget(connectionId))
            return Task.FromResult(false);
        return Task.FromResult(enabled
            ? registry.Enable(connectionId)
            : Disable(connectionId));
    }


    private bool Disable(Guid connectionId)
    {
        registry.Disable(connectionId);
        return true;
    }
}
