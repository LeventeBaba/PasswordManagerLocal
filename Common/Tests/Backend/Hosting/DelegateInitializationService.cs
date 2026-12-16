using PasswordManagerLocal.Common.Backend.Notifications;
using PasswordManagerLocal.Common.Backend;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Hosting;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Tests.Fakes.Discovery;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Runtime;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Backend.Hosting;

internal sealed class DelegateInitializationService : IBackendInitializationService
{
    private readonly Func<CancellationToken, Task> _initialize;

    public DelegateInitializationService(Func<CancellationToken, Task> initialize)
    {
        _initialize = initialize;
    }




    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        _initialize(cancellationToken);
}
