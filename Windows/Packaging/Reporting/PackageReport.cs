using PasswordManagerLocal.Windows.Packaging.Analysis;

namespace PasswordManagerLocal.Windows.Packaging.Reporting;

public sealed record PackageReport(
    string SchemaVersion,
    string RuntimeIdentifier,
    string TargetFramework,
    PackageSummary Summary,
    BaselineAnalysis? Baseline,
    IReadOnlyList<PackageFileEntry> Files);
