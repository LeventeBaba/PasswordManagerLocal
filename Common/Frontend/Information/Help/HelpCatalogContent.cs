namespace PasswordManagerLocal.Common.Frontend.Information.Help;

public sealed record HelpCatalogContent(
    IReadOnlyList<HelpCategory> Categories,
    IReadOnlyDictionary<string, HelpTopic> Topics);
