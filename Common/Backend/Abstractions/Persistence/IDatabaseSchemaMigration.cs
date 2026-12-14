using Microsoft.Data.Sqlite;

namespace PasswordManagerLocal.Common.Backend.Abstractions.Persistence;

internal interface IDatabaseSchemaMigration
{
    int SourceVersion { get; }
    int TargetVersion { get; }

    Task ValidateSourceAsync(SqliteConnection connection, SqliteTransaction? transaction, CancellationToken ct);


    Task ApplyAsync(SqliteConnection connection, SqliteTransaction transaction, CancellationToken ct);
}
