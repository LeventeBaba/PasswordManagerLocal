namespace PasswordManagerLocal.Common.Frontend.Information.Help;

internal sealed record HelpSearchDocument(HelpTopic Topic, string Category, string CategoryText, string Title,
    string Summary, string[] Keywords, HelpSearchSection[] Sections);
