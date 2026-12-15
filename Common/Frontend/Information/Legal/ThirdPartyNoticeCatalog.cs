namespace PasswordManagerLocal.Common.Frontend.Information.Legal;

public sealed record ThirdPartyNoticeCatalog(
    int SchemaVersion,
    DateOnly ReviewedDate,
    IReadOnlyList<ThirdPartyNotice> Notices);
