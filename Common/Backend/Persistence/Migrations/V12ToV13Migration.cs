using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using Microsoft.Data.Sqlite;

namespace PasswordManagerLocal.Common.Backend.Persistence.Migrations;

internal sealed class V12ToV13Migration : IDatabaseSchemaMigration
{
    private const string ScriptResource =
        "PasswordManagerLocal.Common.Backend.Persistence.Migrations.V12ToV13.sql";

    private static readonly string[] SourceTables =
    [
        "Users", "Devices", "LocalDeviceIdentity", "SyncItems",
        "UserDevices", "LocalUserDevices", "SyncQueueItems", "SyncTombstones",
        "SyncVersionClockState", "UserSyncSnapshots", "UserSyncStates", "UserRevisionKnowledge",
        "UserControlOperations", "UserControlStates", "UserMembershipAuthorizations", "UserOriginRemovalCutoffs",
        "DeviceEnrollmentCommits", "DeletedUserBarriers", "UserLoginIdentityStates", "UserCanonicalCheckpoints",
        "UserSyncFaults"
    ];

    private static readonly (string Table, string[] Columns)[] RebuiltTables =
    [
        ("UserSyncSnapshots", ["Id", "ConflictingSnapshotHash", "CreatedAtUtc", "EnvelopePayload", "LastReceivedFromDeviceId", "MembershipEpoch", "OriginDeviceId", "OriginInstanceId", "OriginRevision", "OriginSignPublicKey", "OriginSignature", "QuarantineReason", "ReceivedAtUtc", "SnapshotHash", "Status", "UserId", "UserKeyEpoch"]),
        ("UserRevisionKnowledge", ["UserId", "OriginDeviceId", "OriginInstanceId", "UserKeyEpoch", "HighestMergedRevision", "HighestStoredRevision", "HighestStoredSnapshotHash", "LastUpdatedAtUtc"]),
        ("UserSyncFaults", ["Id", "AffectedComponent", "BlocksGarbageCollection", "BlocksLifecycle", "BlocksLogin", "BlocksMerge", "BlocksPublishing", "ConflictingHash", "DiagnosticCode", "ExpectedHash", "FirstDetectedAtUtc", "KeyEpoch", "Kind", "LastDetectedAtUtc", "LastRecoveryAttemptAtUtc", "MembershipEpoch", "NextRecoveryAttemptAtUtc", "ObservedHash", "OriginDeviceId", "OriginInstanceId", "OriginRevision", "RecoveredAtUtc", "RecoveryAttemptCount", "Scope", "Status", "SupersedingRevision", "UserId"])
    ];

    private const string RebuiltIndexes = """
        CREATE UNIQUE INDEX "IX_UserSyncSnapshots_UserId_OriginDeviceId_OriginInstanceId_UserKeyEpoch" ON "UserSyncSnapshots" ("UserId", "OriginDeviceId", "OriginInstanceId", "UserKeyEpoch");
        CREATE INDEX "IX_UserSyncSnapshots_UserId_Status_ReceivedAtUtc" ON "UserSyncSnapshots" ("UserId", "Status", "ReceivedAtUtc");
        CREATE INDEX "IX_UserRevisionKnowledge_UserId_HighestMergedRevision" ON "UserRevisionKnowledge" ("UserId", "HighestMergedRevision");
        CREATE INDEX "IX_UserRevisionKnowledge_UserId_HighestStoredRevision" ON "UserRevisionKnowledge" ("UserId", "HighestStoredRevision");
        CREATE INDEX "IX_UserSyncFaults_UserId_Status_Scope" ON "UserSyncFaults" ("UserId", "Status", "Scope");
        CREATE INDEX "IX_UserSyncFaults_UserId_Scope_Kind_OriginDeviceId_OriginInstanceId_KeyEpoch" ON "UserSyncFaults" ("UserId", "Scope", "Kind", "OriginDeviceId", "OriginInstanceId", "KeyEpoch");
        """;

    public int SourceVersion => 12;
    public int TargetVersion => 13;

    public async Task ValidateSourceAsync(SqliteConnection connection, SqliteTransaction? transaction, CancellationToken ct)
    {
        var tables = new HashSet<string>(StringComparer.Ordinal);
        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "SELECT name FROM sqlite_schema WHERE type = 'table' AND name NOT LIKE 'sqlite_%';";
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                tables.Add(reader.GetString(0));
        }

        // The production initializer installs this separately from InitialSchema.sql.
        tables.Remove("UserRecoveryJournals");
        if (!tables.SetEquals(SourceTables))
            throw new InvalidDataException("The source vault does not have the expected production format-12 tables.");

        foreach (var (table, expectedColumns) in RebuiltTables)
        {
            var columns = new HashSet<string>(StringComparer.Ordinal);
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = $"PRAGMA table_info({Quote(table)});";
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                columns.Add(reader.GetString(1));
            // The migration copies and compares columns by name.
            if (!columns.SetEquals(expectedColumns))
                throw new InvalidDataException($"The format-12 table {table} has unexpected columns.");
        }
    }


    public async Task ApplyAsync(SqliteConnection connection, SqliteTransaction transaction, CancellationToken ct)
    {
        using var stream = typeof(V12ToV13Migration).Assembly.GetManifestResourceStream(ScriptResource)
            ?? throw new InvalidOperationException("The format-12-to-13 migration script is missing.");
        using var reader = new StreamReader(stream);
        await AppDatabaseInitializer.ExecuteAsync(connection, transaction, await reader.ReadToEndAsync(ct), ct);

        foreach (var (table, columns) in RebuiltTables)
        {
            var source = Quote(table + "_Format12");
            var target = Quote(table);
            var columnList = string.Join(", ", columns.Select(Quote));
            await using var check = connection.CreateCommand();
            check.Transaction = transaction;
            check.CommandText = $"""
                SELECT (SELECT count(*) FROM {source}) = (SELECT count(*) FROM {target})
                    AND NOT EXISTS (SELECT {columnList} FROM {source} EXCEPT SELECT {columnList} FROM {target})
                    AND NOT EXISTS (SELECT {columnList} FROM {target} EXCEPT SELECT {columnList} FROM {source});
                """;
            if (Convert.ToInt64(await check.ExecuteScalarAsync(ct)) != 1)
                throw new InvalidDataException($"Migration changed existing values in {table}.");

            await AppDatabaseInitializer.ExecuteAsync(connection, transaction, $"DROP TABLE {source};", ct);
        }

        await AppDatabaseInitializer.ExecuteAsync(connection, transaction, RebuiltIndexes, ct);
    }


    private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}
