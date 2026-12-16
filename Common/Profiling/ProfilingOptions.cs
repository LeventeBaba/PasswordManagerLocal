using System.Globalization;

namespace PasswordManagerLocal.Common.Profiling;

internal sealed record ProfilingOptions(
    string Scenario, InventoryDataset Dataset, int Warmup, int Iterations, string Output, bool Traced)
{
    internal const string Usage = """
        Usage: PasswordManagerLocal.Common.Profiling --output <new-json-file>
            [--scenario Inventory|SnapshotInventory|ControlInventory]
            [--dataset Typical|HistoryHeavy] [--warmup 10] [--iterations 30] [--traced true|false]
        """;

    internal static ProfilingOptions Parse(string[] args)
    {
        if (args.Length % 2 != 0)
            throw new ArgumentException(Usage);

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index < args.Length; index += 2)
        {
            var name = args[index];
            if (name is not ("--scenario" or "--dataset" or "--warmup" or "--iterations" or "--output" or "--traced") ||
                !values.TryAdd(name, args[index + 1]))
            {
                throw new ArgumentException($"Unexpected or duplicate option '{name}'.");
            }
        }

        var scenario = values.GetValueOrDefault("--scenario", "Inventory");
        if (scenario is not ("Inventory" or "SnapshotInventory" or "ControlInventory"))
            throw new ArgumentException("Choose Inventory, SnapshotInventory, or ControlInventory.");

        if (!values.TryGetValue("--output", out var output) || string.IsNullOrWhiteSpace(output))
            throw new ArgumentException(Usage);

        var outputPath = Path.GetFullPath(output);
        if (!string.Equals(Path.GetExtension(outputPath), ".json", StringComparison.OrdinalIgnoreCase) || Path.Exists(outputPath))
            throw new ArgumentException("Choose a new .json file for the results.");

        return new ProfilingOptions(
            scenario,
            InventoryDataset.FromName(values.GetValueOrDefault("--dataset", "Typical")),
            ParseCount(values, "--warmup", "10", 0),
            ParseCount(values, "--iterations", "30", 1),
            outputPath,
            bool.Parse(values.GetValueOrDefault("--traced", "false")));
    }


    private static int ParseCount(Dictionary<string, string> values, string option, string defaultValue, int minimum)
    {
        if (!int.TryParse(values.GetValueOrDefault(option, defaultValue), NumberStyles.None,
                CultureInfo.InvariantCulture, out var value) || value < minimum || value > 10_000)
        {
            throw new ArgumentException($"{option} must be an integer from {minimum} to 10000.");
        }
        return value;
    }
}
