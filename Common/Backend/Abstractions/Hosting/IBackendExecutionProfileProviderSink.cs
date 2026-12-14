using PasswordManagerLocal.Common.Backend.Abstractions.Services;

namespace PasswordManagerLocal.Common.Backend.Abstractions.Hosting;

internal interface IBackendExecutionProfileProviderSink
{
    void SetExecutionProfileProvider(IBackendExecutionProfileProvider executionProfileProvider);
}
