using PasswordManagerLocal.Common.Frontend.Theming;

namespace PasswordManagerLocal.Common.Frontend.Abstractions.Theming;

public interface IAppThemeResourceLoader
{
    ValueTask<IAppThemeResourceSet> LoadAsync(
        AppThemeDescriptor descriptor,
        CancellationToken cancellationToken = default);
}
