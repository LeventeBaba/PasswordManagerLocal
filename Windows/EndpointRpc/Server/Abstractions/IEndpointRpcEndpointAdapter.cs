using PasswordManagerLocal.Common.Core.Abstractions.Endpoints;
using PasswordManagerLocal.Windows.EndpointRpc.Server.Dispatch;

namespace PasswordManagerLocal.Windows.EndpointRpc.Server.Abstractions;

public interface IEndpointRpcEndpointAdapter
{
    IEndpoints GetEndpoints(EndpointRequestContext context);
}
