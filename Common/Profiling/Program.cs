using System.Text.Json;

namespace PasswordManagerLocal.Common.Profiling;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args.Length == 1 && args[0] is ("-h" or "--help"))
        {
            Console.WriteLine(ProfilingOptions.Usage);
            return 0;
        }

        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cancellation.Cancel();
        };

        try
        {
            var options = ProfilingOptions.Parse(args);
            var report = await new InventoryProfilingRun(options).RunAsync(cancellation.Token);
            Directory.CreateDirectory(Path.GetDirectoryName(options.Output)!);
            await using var file = new FileStream(options.Output, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await JsonSerializer.SerializeAsync(file, report, ProfilingJsonContext.Default.ProfilingReport, cancellation.Token);
            foreach (var result in report.Results)
            {
                var reads = result.MeasuredReads;
                Console.WriteLine(FormattableString.Invariant(
                    $"{result.Name}  median {result.MedianMilliseconds:F3} ms  p95 {result.P95Milliseconds:F3} ms  {result.AdvertisedEntries} entries"));
                Console.WriteLine(
                    $"  SQL reads {reads.SqlReadCommands}  rows {reads.SqlRowsReturned}  envelope bytes {reads.EnvelopeBytesRead}");
            }
            Console.WriteLine($"Results written to {options.Output}");
            return 0;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            Console.Error.WriteLine("Profiling cancelled.");
            return 130;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }
}
