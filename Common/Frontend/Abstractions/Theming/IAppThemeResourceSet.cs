using Avalonia.Controls;

namespace PasswordManagerLocal.Common.Frontend.Abstractions.Theming;

public interface IAppThemeResourceSet : IDisposable
{
    AppThemeId ThemeId { get; }

    IResourceProvider Provider { get; }

    bool TryGetResource(string name, out object? value);
}
