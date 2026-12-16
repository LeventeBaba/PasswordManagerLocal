using PasswordManagerLocal.Windows.IPC.Contracts;
using PasswordManagerLocal.Common.Core.Models.Runtime;
using PasswordManagerLocal.Common.Core.Models.Notifications;
using PasswordManagerLocal.Common.Core.Abstractions.Notifications;
using PasswordManagerLocal.Windows.EndpointRpc.Client.Abstractions;

namespace PasswordManagerLocal.Windows.Frontend.Abstractions.AgentConnection;

public interface IWindowsAgentControlConnection : IEndpointRpcAgentConnection, IFrontendChangeStreamClient
{
    Task<bool> ConnectAsync(CancellationToken cancellationToken = default);


    Task<WindowsBackgroundSyncStateDto> GetBackgroundSyncStateAsync(
        CancellationToken cancellationToken = default);


    Task<WindowsBackgroundSyncStateDto> SetBackgroundSyncEnabledAsync(
        bool isEnabled,
        CancellationToken cancellationToken = default);


    Task<bool> ReloadApplicationPreferencesAsync(CancellationToken cancellationToken = default);
}
