namespace PasswordManagerLocal.Common.Frontend.Information.Help;

public sealed record HelpSection(
    string Id, HelpSectionKind Kind, HelpPlatform Platform, string Title, string Body);
