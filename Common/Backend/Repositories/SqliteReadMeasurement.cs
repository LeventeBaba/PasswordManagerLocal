namespace PasswordManagerLocal.Common.Backend.Repositories;

internal sealed class SqliteReadMeasurement
{
    private static readonly AsyncLocal<SqliteReadMeasurement?> Active = new();
    private long _commands;
    private long _rows;
    private long _envelopeBytes;

    private SqliteReadMeasurement()
    {
    }

    internal static SqliteReadMeasurement? Current => Active.Value;

    internal static async Task<(T Result, Statistics Reads)> CaptureAsync<T>(Func<Task<T>> read)
    {
        var previous = Active.Value;
        var measurement = new SqliteReadMeasurement();
        Active.Value = measurement;
        try
        {
            var result = await read();
            return (result, new Statistics(measurement._commands, measurement._rows, measurement._envelopeBytes));
        }
        finally
        {
            Active.Value = previous;
        }
    }

    internal void RecordRead(int rows)
    {
        Interlocked.Increment(ref _commands);
        Interlocked.Add(ref _rows, rows);
    }

    internal void RecordEnvelopeBytes(int bytes) => Interlocked.Add(ref _envelopeBytes, bytes);

    internal readonly record struct Statistics(long SqlReadCommands, long SqlRowsReturned, long EnvelopeBytesRead);
}
