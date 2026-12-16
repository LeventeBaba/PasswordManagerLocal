using PasswordManagerLocal.Common.Core.Abstractions.Endpoints;
using PasswordManagerLocal.Windows.EndpointRpc.Server.Abstractions;
using PasswordManagerLocal.Windows.EndpointRpc.Server.Dispatch;

namespace PasswordManagerLocal.Windows.Tests.Fakes.EndpointRpc.Endpoints;

public sealed class ExceptionEndpointAdapter : IEndpointRpcEndpointAdapter
{
    private readonly Exception _exception;

    public ExceptionEndpointAdapter(Exception exception) =>
        _exception = exception ?? throw new ArgumentNullException(nameof(exception));

    public EndpointRequestContext? LastContext { get; private set; }

    public IEndpoints GetEndpoints(EndpointRequestContext context)
    {
        LastContext = context ?? throw new ArgumentNullException(nameof(context));
        throw _exception;
    }
}
