namespace PasswordManagerLocal.Common.Profiling;

internal sealed record InventoryDataset(
    string Name,
    int LinkedUsers,
    int UnrelatedUsers,
    int SnapshotsPerUser,
    int ControlOperationsPerUser,
    int PasswordPayloadBytes,
    int Seed)
{
    internal static InventoryDataset FromName(string name) => name switch
    {
        "Typical" => new(name, 1, 1, 3, 2, 4 * 1024, 6701),
        "HistoryHeavy" => new(name, 4, 8, 16, 24, 32 * 1024, 6701),
        _ => throw new ArgumentException("Choose the Typical or HistoryHeavy dataset.")
    };
}
