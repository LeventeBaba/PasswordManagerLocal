using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PasswordManagerLocal.Common.Tests.Architecture;

[TestClass]
public sealed class AndroidUiSessionArchitectureTests
{
    [TestMethod]
    public void AndroidUsesActivityLifetimeFactoryAndFreshUiSession()
    {
        var root = TestRepository.Root;
        var app = File.ReadAllText(Path.Combine(root, "Android", "Frontend", "PasswordManagerLocalApplication.cs"));
        var activity = File.ReadAllText(Path.Combine(root, "Android", "Frontend", "MainActivity.cs"));
        var commonApp = File.ReadAllText(Path.Combine(root, "Common", "Frontend", "App.cs"));

        StringAssert.Contains(app, ": AvaloniaAndroidApplication<App>");
        Assert.IsFalse(activity.Contains("CreateAppBuilder", StringComparison.Ordinal));
        Assert.IsFalse(activity.Contains("CustomizeAppBuilder", StringComparison.Ordinal));
        Assert.IsFalse(activity.Contains("ISingleViewApplicationLifetime", StringComparison.Ordinal));
        StringAssert.Contains(activity, "new FrontendUiSession");
        StringAssert.Contains(activity, "DisposeSessionAsync");
        StringAssert.Contains(commonApp, "IActivityApplicationLifetime");
        StringAssert.Contains(commonApp, "MainViewFactory = static () => new MainView()");
        Assert.IsFalse(commonApp.Contains("AuthSessionRegistry AuthSessionRegistry", StringComparison.Ordinal));
    }


    [TestMethod]
    public void ActivityBoundPlatformServicesAreSessionInstances()
    {
        var root = TestRepository.Root;
        var services = new[]
        {
            Path.Combine("Platform", "ClipboardService.cs"),
            Path.Combine("Platform", "QrImagePickerService.cs"),
            Path.Combine("Platform", "SoftwareKeyboardService.cs"),
            Path.Combine("QrCodes", "EnrollmentQrCodeCameraScannerService.cs"),
            Path.Combine("Sessions", "SensitiveDataVisibilityService.cs")
        };
        foreach (var relativePath in services)
        {
            var source = File.ReadAllText(Path.Combine(root, "Common", "Frontend", "Services", relativePath));
            Assert.IsFalse(source.Contains("public static class", StringComparison.Ordinal), relativePath);
        }

        var platformServices = File.ReadAllText(Path.Combine(
            root, "Common", "Frontend", "Services", "Platform", "FrontendPlatformServices.cs"));
        StringAssert.Contains(platformServices, "CancellationToken LifetimeToken");
        StringAssert.Contains(platformServices, "public void Deactivate()");
        StringAssert.Contains(platformServices, "SensitiveData.ClearSubscribers()");
    }
}
