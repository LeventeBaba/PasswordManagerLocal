using PasswordManagerLocal.Windows.Packaging.Merging;

namespace PasswordManagerLocal.Windows.Packaging.Reporting;

public sealed record PackageFileEntry(
    string RelativePath,
    PackageFileSource Source,
    long Length,
    string Sha256,
    PackageMergeAction Action,
    string Classification);
