namespace PasswordManagerLocal.Common.Frontend.Information.Legal;

public sealed record ThirdPartyPackage(
    string Name,
    string Version,
    Uri PackagePageUri,
    Uri SourceUri);
