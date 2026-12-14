namespace PasswordManagerLocal.Common.Backend.Repositories;

internal readonly record struct SqliteReadStatistics(long SqlReadCommands, long SqlRowsReturned, long EnvelopeBytesRead);
