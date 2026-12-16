using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Security.Cryptography;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

internal sealed class PresencePair : IAsyncDisposable
{
    public PresencePair(ProductionSyncTestHost source, ProductionSyncTestHost target)
    {
        Source = source;
        Target = target;
    }

    public ProductionSyncTestHost Source { get; }
    public ProductionSyncTestHost Target { get; }

    public async ValueTask DisposeAsync()
    {
        Source.Transport.Disconnect();
        Target.Transport.Disconnect();
        await Target.DisposeAsync();
        await Source.DisposeAsync();
    }
}
