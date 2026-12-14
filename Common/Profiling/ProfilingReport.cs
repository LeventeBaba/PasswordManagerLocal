using PasswordManagerLocal.Common.Backend.Repositories;
using PasswordManagerLocal.Common.Backend.Persistence;

namespace PasswordManagerLocal.Common.Profiling;

internal sealed record ProfilingReport(
    string Scenario,
    InventoryDataset Dataset,
    string Mode,
    string Runtime,
    string Platform,
    string Architecture,
    DateTimeOffset StartedAtUtc,
    int ProcessId,
    int WarmupIterations,
    int TimedIterations,
    bool Traced,
    IReadOnlyList<ProfilingReport.InventoryResult> Results)
{
    internal sealed record InventoryResult(
        string Name,
        int AdvertisedUsers,
        int AdvertisedEntries,
        double MinMilliseconds,
        double MedianMilliseconds,
        double P95Milliseconds,
        double MaxMilliseconds,
        double[] ElapsedMilliseconds,
        SqliteReadStatistics MeasuredReads);
}
