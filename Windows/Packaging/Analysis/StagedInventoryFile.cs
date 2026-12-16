namespace PasswordManagerLocal.Windows.Packaging.Analysis;

internal sealed record StagedInventoryFile(string RelativePath, long Length, string Sha256);
