using PasswordManagerLocal.Common.Contracts.Abstractions.Endpoints;

namespace PasswordManagerLocal.Windows.EndpointRpc.Server;

public interface IEndpointRpcEndpointAdapter
{
    IEndpoints GetEndpoints(EndpointRequestContext context);
}
