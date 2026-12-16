using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Models.Preferences;
using PasswordManagerLocal.Common.Frontend.Services.Preferences;
using PasswordManagerLocal.Common.Frontend.Theming;
using PasswordManagerLocal.Common.Frontend.ViewModels;
using PasswordManagerLocal.Common.Core.Abstractions.Preferences;
using PasswordManagerLocal.Common.Tests.Fakes.Preferences;
using PasswordManagerLocal.Common.Tests.Fakes.Presentation;

namespace PasswordManagerLocal.Common.Tests.Frontend.Settings;

[TestClass]
public sealed class UiPreferencesThemeTransactionTests
{
    [TestMethod]
    public async Task ThemePersistenceFailurePreservesActiveThemeAndRollsBackStore()
    {
        var store = new ScriptedPreferencesStore(DefaultPreferences());
        store.FailWriteNumbers.Add(1);
        var host = new TestAppThemeResourceHost();
        await using var service = await TestUiPreferencesFactory.CreateAsync(
            store: store,
            themeManager: TestAppThemeFactory.CreateManager(host: host));

        var result = await service.SetThemeAsync(AppThemeId.Light);

        Assert.AreEqual(UiPreferenceUpdateStatus.Failed, result.Status);
        Assert.IsFalse(result.PersistenceStateUncertain);
        Assert.AreEqual(AppThemeId.Dark, service.CurrentThemeId);
        Assert.AreEqual(AppThemeId.Dark, host.ActiveThemeId);
        Assert.AreEqual(AppThemeId.Dark, store.Current.Theme);
        Assert.AreEqual(1, host.ReplacementCount);
        Assert.AreEqual(1, store.SuccessfulWrites.Count);
        Assert.AreEqual(AppThemeId.Dark, store.SuccessfulWrites[0].Theme);
    }


    [TestMethod]
    public async Task ApplyFailureRollsBackPersistenceAndKeepsCommittedResources()
    {
        var store = new ScriptedPreferencesStore(DefaultPreferences());
        var host = new TestAppThemeResourceHost();
        await using var service = await TestUiPreferencesFactory.CreateAsync(
            store: store,
            themeManager: TestAppThemeFactory.CreateManager(host: host));
        var active = host.ActiveResources;
        host.ReplaceFailure = new InvalidOperationException("simulated dispatcher-host failure");

        var result = await service.SetThemeAsync(AppThemeId.Light);

        Assert.AreEqual(UiPreferenceUpdateStatus.Failed, result.Status);
        Assert.IsFalse(result.PersistenceStateUncertain);
        Assert.AreEqual(AppThemeId.Dark, service.CurrentThemeId);
        Assert.AreSame(active, host.ActiveResources);
        Assert.AreEqual(AppThemeId.Dark, store.Current.Theme);
        CollectionAssert.AreEqual(
            new[] { AppThemeId.Light, AppThemeId.Dark },
            store.SuccessfulWrites.Select(preferences => preferences.Theme).ToArray());
    }


    [TestMethod]
    public async Task ConcurrentLanguageThemeAndAnimationWritesAreSerializedAndCoherent()
    {
        var firstWriteEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirstWrite = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var store = new ScriptedPreferencesStore(DefaultPreferences())
        {
            BeforeWrite = async (writeNumber, _, cancellationToken) =>
            {
                if (writeNumber != 1)
                    return;
                firstWriteEntered.TrySetResult();
                await releaseFirstWrite.Task.WaitAsync(cancellationToken);
            }
        };
        await using var service = await TestUiPreferencesFactory.CreateAsync(store: store);

        var theme = service.SetThemeAsync(AppThemeId.Light);
        await firstWriteEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var language = service.SetLanguageAsync(AppLanguage.Hungarian);
        var animations = service.SetInterfaceAnimationsEnabledAsync(false);
        releaseFirstWrite.TrySetResult();
        var results = await Task.WhenAll(theme, language, animations);

        Assert.IsTrue(results.All(result => result.Status == UiPreferenceUpdateStatus.Applied));
        Assert.AreEqual(1, store.MaximumConcurrentWrites);
        Assert.AreEqual(3, store.SuccessfulWrites.Count);
        Assert.IsTrue(store.SuccessfulWrites[0].InterfaceAnimationsEnabled);
        Assert.IsTrue(store.SuccessfulWrites.All(preferences => preferences.Theme == AppThemeId.Light));
        Assert.AreEqual(AppLanguage.Hungarian, store.Current.Language);
        Assert.AreEqual(AppThemeId.Light, store.Current.Theme);
        Assert.IsFalse(store.Current.InterfaceAnimationsEnabled);
        Assert.AreEqual(AppLanguage.Hungarian, service.CurrentLanguage);
        Assert.AreEqual(AppThemeId.Light, service.CurrentThemeId);
        Assert.IsFalse(service.InterfaceAnimationsEnabled);
        Assert.IsTrue(store.SuccessfulWrites.All(preferences =>
            preferences.SchemaVersion == ApplicationPreferences.CurrentSchemaVersion));
    }


    [TestMethod]
    public async Task RollbackCompletesBeforeFollowingPreferenceWrite()
    {
        var store = new ScriptedPreferencesStore(DefaultPreferences());
        await using var service = await TestUiPreferencesFactory.CreateAsync(store: store);
        Assert.AreEqual(
            UiPreferenceUpdateStatus.Applied,
            (await service.SetLanguageAsync(AppLanguage.Hungarian)).Status);
        store.FailWriteNumbers.Add(2);

        var failedTheme = await service.SetThemeAsync(AppThemeId.Light);
        var animation = await service.SetInterfaceAnimationsEnabledAsync(false);

        Assert.AreEqual(UiPreferenceUpdateStatus.Failed, failedTheme.Status);
        Assert.IsFalse(failedTheme.PersistenceStateUncertain);
        Assert.AreEqual(UiPreferenceUpdateStatus.Applied, animation.Status);
        Assert.AreEqual(AppLanguage.Hungarian, store.Current.Language);
        Assert.AreEqual(AppThemeId.Dark, store.Current.Theme);
        Assert.IsFalse(store.Current.InterfaceAnimationsEnabled);
        Assert.AreEqual(AppLanguage.Hungarian, service.CurrentLanguage);
        Assert.AreEqual(AppThemeId.Dark, service.CurrentThemeId);
        Assert.IsFalse(service.InterfaceAnimationsEnabled);
    }


    [TestMethod]
    public async Task ThemeReplacementPreservesEditorStateAndViewModelIdentity()
    {
        var store = new ScriptedPreferencesStore(DefaultPreferences());
        await using var service = await TestUiPreferencesFactory.CreateAsync(store: store);
        using var editor = new ThemeAwareDraftViewModel(service)
        {
            Draft = "unsaved secret draft",
            SearchText = "needle",
            Selection = 7,
            NavigationIndex = 2,
            IsDialogOpen = true,
            EnrollmentCode = "pending-enrollment"
        };
        var identity = editor;

        var result = await service.SetThemeAsync(AppThemeId.Light);

        Assert.AreEqual(UiPreferenceUpdateStatus.Applied, result.Status);
        Assert.AreSame(identity, editor);
        Assert.AreEqual(1, editor.ThemeChangeCount);
        Assert.AreEqual("unsaved secret draft", editor.Draft);
        Assert.AreEqual("needle", editor.SearchText);
        Assert.AreEqual(7, editor.Selection);
        Assert.AreEqual(2, editor.NavigationIndex);
        Assert.IsTrue(editor.IsDialogOpen);
        Assert.AreEqual("pending-enrollment", editor.EnrollmentCode);
    }


    private static ApplicationPreferences DefaultPreferences() =>
        new()
        {
            SchemaVersion = ApplicationPreferences.CurrentSchemaVersion,
            Language = AppLanguage.English,
            Theme = AppThemeId.Dark,
            InterfaceAnimationsEnabled = true
        };
}
