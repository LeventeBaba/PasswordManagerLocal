using PasswordManagerLocal.Common.Frontend.Theming;
using PasswordManagerLocal.Common.Frontend.Abstractions.Theming;

namespace PasswordManagerLocal.Common.Tests.Fakes.Presentation;

public static class TestAppThemeFactory
{
    public static AppThemeManager CreateManager(
        IAppThemeResourceLoader? loader = null,
        IAppThemeDispatcher? dispatcher = null,
        IAppThemeResourceHost? host = null) =>
        new(
            AppThemeCatalog.CreateDefault(),
            loader ?? new TestAppThemeResourceLoader(),
            dispatcher ?? new TestAppThemeDispatcher(),
            host ?? new TestAppThemeResourceHost());
}
