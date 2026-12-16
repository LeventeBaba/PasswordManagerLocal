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
    IReadOnlyList<InventoryResult> Results);
