namespace PasswordManagerLocal.Common.Tests.TestInfrastructure;

internal sealed class NoopAsyncDisposable : IAsyncDisposable
{
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
