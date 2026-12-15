using PasswordManagerLocal.Common.Contracts.Models.Runtime;

namespace PasswordManagerLocal.Common.Backend.Abstractions.Hosting;

public interface IBackendRuntimeLease : IAsyncDisposable
{
    BackendLifetimeReason Reason { get; }
}
