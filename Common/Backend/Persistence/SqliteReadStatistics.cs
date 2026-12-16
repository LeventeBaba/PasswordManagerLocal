namespace PasswordManagerLocal.Common.Backend.Persistence;

internal readonly record struct SqliteReadStatistics(long SqlReadCommands, long SqlRowsReturned, long EnvelopeBytesRead);
