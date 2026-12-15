using Avalonia;
using Avalonia.Headless;
using ReactiveUI.Avalonia;
using PasswordManagerLocal.Common.Frontend;

namespace PasswordManagerLocal.Windows.Tests.EndpointRpc.Frontend;

public static class RefreshTestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .WithInterFont()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions())
        .UseReactiveUI(_ => { });
}
