namespace PasswordManagerLocal.Windows.Packaging.Merging;

internal sealed class MergeInventoryFile
{
    private string? _sha256;

    public MergeInventoryFile(string relativePath, string absolutePath, long length)
    {
        RelativePath = relativePath;
        AbsolutePath = absolutePath;
        Length = length;
    }

    public string RelativePath { get; }
    public string AbsolutePath { get; }
    public long Length { get; }

    public string GetSha256() => _sha256 ??= DeterministicDirectoryMerger.ComputeSha256(AbsolutePath);
}
