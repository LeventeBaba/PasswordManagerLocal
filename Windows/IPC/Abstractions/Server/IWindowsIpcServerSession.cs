namespace PasswordManagerLocal.Windows.IPC.Abstractions.Server;

public interface IWindowsIpcServerSession : IAsyncDisposable
{
    Task RunAsync(CancellationToken cancellationToken = default);
}
