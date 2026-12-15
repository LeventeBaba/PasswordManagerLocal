using PasswordManagerLocal.Common.Core.Abstractions.Endpoints;

namespace PasswordManagerLocal.Common.Backend.Abstractions.Hosting;

public interface IInteractiveBackendSession : IAsyncDisposable
{
    IEndpoints Endpoints { get; }
    bool AcceptsNewOperations { get; }
    bool IsClosing { get; }
    int ActiveOperationCount { get; }
}
