using PasswordManagerLocal.Windows.Agent.Endpoint;

namespace PasswordManagerLocal.Windows.Agent.Abstractions;

public interface IWindowsAgentEndpointHost : IAsyncDisposable
{
    WindowsAgentEndpointHostSnapshot Snapshot { get; }
    Task Completion { get; }
    event EventHandler? StateChanged;

    Task StartAsync(CancellationToken cancellationToken = default);


    Task StopAsync(CancellationToken cancellationToken = default);
}
