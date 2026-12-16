using PasswordManagerLocal.Windows.Packaging.Reporting;

namespace PasswordManagerLocal.Windows.Packaging.Merging;

public sealed record MergeResult(
    IReadOnlyList<PackageFileEntry> Files,
    PackageSummary Summary);
