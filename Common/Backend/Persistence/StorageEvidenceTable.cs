namespace PasswordManagerLocal.Common.Backend.Persistence;

internal sealed record StorageEvidenceTable(string Name, string[] Keys, StorageRetentionReason Reason,
    string[] References, string? Status = null);
