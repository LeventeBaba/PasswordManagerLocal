using PasswordManagerLocal.Common.Backend.Hosting;
using PasswordManagerLocal.Common.Tests.Fakes.Discovery;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Runtime;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using static PasswordManagerLocal.Common.Tests.Backend.Hosting.BackendRuntimeTestSupport;

namespace PasswordManagerLocal.Common.Tests.Backend.Hosting;

internal sealed class FailingDisposalProvider(IServiceProvider inner) : IServiceProvider, IAsyncDisposable
{
    public object? GetService(Type serviceType) => inner.GetService(serviceType);


    public async ValueTask DisposeAsync()
    {
        if (inner is IAsyncDisposable disposable) await disposable.DisposeAsync();
        throw new IOException("Injected incomplete provider shutdown");
    }
}
