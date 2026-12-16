using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Models.Preferences;
using PasswordManagerLocal.Common.Core.Models.Runtime;
using PasswordManagerLocal.Common.Core.Responses;
using PasswordManagerLocal.Common.Core.Responses.Vault;
using PasswordManagerLocal.Common.Core.Abstractions.Endpoints;
using PasswordManagerLocal.Common.Core.Abstractions.Runtime;
using PasswordManagerLocal.Common.Frontend.Localization;
using PasswordManagerLocal.Common.Frontend.ViewModels;
using PasswordManagerLocal.Common.Tests.Fakes.BackgroundSync;
using PasswordManagerLocal.Common.Tests.Fakes.Preferences;
using PasswordManagerLocal.Common.Tests.Fakes.Presentation;
using PasswordManagerLocal.Common.Frontend.Abstractions.Localization;
using PasswordManagerLocal.Common.Frontend.ViewModels.Shell;

namespace PasswordManagerLocal.Common.Tests.Frontend.ViewModels;

[TestClass]
public sealed class MainViewModelHeaderPrivacyTests
{
    [TestMethod]
    [DataRow("private-login-name")]
    [DataRow("")]
    public async Task IdleHeaderDoesNotRevealUsernameOrFallbackEmailAfterRememberedSignIn(string username)
    {
        await using var preferences = await TestUiPreferencesFactory.CreateAsync(
            resourceLoader: new HeaderPrivacyLocalizationLoader());
        var endpoints = DispatchProxy.Create<IEndpoints, HeaderEndpoints>();
        var recording = (HeaderEndpoints)(object)endpoints;
        recording.Profile.Username = username;
        await using var runtime = new ReadyRuntime();
        using var shell = new MainViewModel(endpoints, runtime, new FakeBackgroundSyncSettingsClient(), preferences,
            deadlineScheduler: new ManualFrontendDeadlineScheduler());
        var initialization = shell.InitializeAsync();
        runtime.Ready.TrySetResult();

        await initialization;
        Assert.IsTrue(shell.IsAuthenticated);
        shell.ClearStatusMessage();

        Assert.AreEqual("Signed in", shell.HeaderSubtitle);
        Assert.IsTrue(shell.IsHeaderSubtitleIdle);
        Assert.IsTrue(shell.HasHeaderSubtitle);
        Assert.IsFalse(shell.HeaderSubtitle.Contains("private-login-name", StringComparison.Ordinal));
        Assert.IsFalse(shell.HeaderSubtitle.Contains(recording.Profile.Email, StringComparison.Ordinal));
        Assert.AreEqual(username, shell.ProfileViewModel.Username,
            "The explicit account view still needs the actual username.");
    }


    [TestMethod]
    public async Task HeaderKeepsMessagePriorityAndLocalizesIdleStatusWithoutKeepingItAfterLogout()
    {
        await using var preferences = await TestUiPreferencesFactory.CreateAsync(
            resourceLoader: new HeaderPrivacyLocalizationLoader());
        var endpoints = DispatchProxy.Create<IEndpoints, HeaderEndpoints>();
        await using var runtime = new ReadyRuntime();
        using var shell = new MainViewModel(endpoints, runtime, new FakeBackgroundSyncSettingsClient(), preferences,
            deadlineScheduler: new ManualFrontendDeadlineScheduler());
        var initialization = shell.InitializeAsync();
        Assert.AreEqual("Initializing services...", shell.HeaderSubtitle);
        Assert.IsTrue(shell.IsHeaderSubtitleInformation);
        Assert.IsFalse(shell.IsHeaderSubtitleIdle);

        runtime.Ready.TrySetResult();
        await initialization;
        Assert.AreEqual("Remembered session restored.", shell.HeaderSubtitle);
        Assert.IsTrue(shell.IsHeaderSubtitleSuccess);
        Assert.IsFalse(shell.IsHeaderSubtitleIdle);
        shell.ClearStatusMessage();
        Assert.AreEqual("Signed in", shell.HeaderSubtitle);

        var languageChange = await preferences.SetLanguageAsync(AppLanguage.Hungarian);
        Assert.IsTrue(languageChange.IsSuccess);
        Assert.AreEqual("Bejelentkezve", shell.HeaderSubtitle);

        // The completed failing endpoint exercises the real notification path.
        shell.IsCurrentRememberMeEnabled = false;
        Assert.IsTrue(shell.IsHeaderSubtitleError);
        Assert.IsFalse(shell.IsHeaderSubtitleIdle);
        Assert.AreEqual(preferences.GetString("Shell_RememberMeUpdateFailed"), shell.HeaderSubtitle);
        shell.ClearStatusMessage();
        Assert.AreEqual("Bejelentkezve", shell.HeaderSubtitle);

        await shell.RequestLogoutAsync();
        shell.ClearStatusMessage();
        Assert.IsFalse(shell.IsAuthenticated);
        Assert.IsFalse(shell.IsHeaderSubtitleIdle);
        Assert.IsFalse(shell.HasHeaderSubtitle);
    }
}
