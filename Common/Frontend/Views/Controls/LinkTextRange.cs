namespace PasswordManagerLocal.Common.Frontend.Views.Controls;

internal sealed class LinkTextRange(int startIndex, int endIndex, Uri uri)
{
    public int StartIndex { get; } = startIndex;

    public int EndIndex { get; } = endIndex;

    public Uri Uri { get; } = uri;
}
