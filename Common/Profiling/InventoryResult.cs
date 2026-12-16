using PasswordManagerLocal.Common.Backend.Persistence;

namespace PasswordManagerLocal.Common.Profiling;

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
