using PasswordManagerLocal.Windows.Agent.DatabaseReset;
using PasswordManagerLocal.Windows.Agent.Abstractions;

namespace PasswordManagerLocal.Windows.Tests.Fakes.Agent;

internal sealed class FakeWindowsAgentDatabaseResetCoordinator : IWindowsAgentDatabaseResetCoordinator
{
    public bool IsResetting { get; set; }
    public DatabaseResetResultDto Result { get; set; } = new(true, false, null);
    public int ResetCount { get; private set; }

    public Task<DatabaseResetResultDto> ResetAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ResetCount++;
        return Task.FromResult(Result);
    }
}
