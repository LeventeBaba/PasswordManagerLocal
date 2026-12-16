using PasswordManagerLocal.Common.Core.Abstractions.Endpoints;
using PasswordManagerLocal.Windows.EndpointRpc.Server.Abstractions;
using PasswordManagerLocal.Windows.EndpointRpc.Server.Dispatch;

namespace PasswordManagerLocal.Windows.Tests.Fakes.EndpointRpc.Endpoints;

internal sealed class FixedEndpointRpcEndpointAdapter : IEndpointRpcEndpointAdapter, IEndpointRpcSessionReadiness
{
    private readonly IEndpoints _endpoints;

    public FixedEndpointRpcEndpointAdapter(IEndpoints endpoints) =>
        _endpoints = endpoints ?? throw new ArgumentNullException(nameof(endpoints));




    public IEndpoints GetEndpoints(EndpointRequestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _endpoints;
    }


    public bool IsReady(PasswordManagerLocal.Windows.IPC.Lifecycle.IpcConnectionContext connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        return true;
    }
}
