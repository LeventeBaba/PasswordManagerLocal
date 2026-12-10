
namespace PasswordManagerLocal.Common.Tests.TestInfrastructure.Sync;

internal sealed class EnrolledSyncPair : IAsyncDisposable
{
    public EnrolledSyncPair(
        ProductionSyncTestHost source,
        ProductionSyncTestHost target,
        Guid sourceToken,
        Guid targetToken)
    {
        Source = source;
        Target = target;
        SourceToken = sourceToken;
        TargetToken = targetToken;
    }

    public ProductionSyncTestHost Source { get; }
    public ProductionSyncTestHost Target { get; }
    public Guid SourceToken { get; }
    public Guid TargetToken { get; }

    public async ValueTask DisposeAsync()
    {
        Source.Transport.Disconnect();
        Target.Transport.Disconnect();
        await Target.DisposeAsync();
        await Source.DisposeAsync();
    }
}
