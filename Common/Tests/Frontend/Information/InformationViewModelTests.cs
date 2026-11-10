using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Contracts.Preferences;
using PasswordManagerLocal.Common.Frontend.Information;
using PasswordManagerLocal.Common.Frontend.ViewModels.Information;
using PasswordManagerLocal.Common.Tests.Fakes;

namespace PasswordManagerLocal.Common.Tests.Frontend.Information;

[TestClass]
public sealed class InformationViewModelTests
{
    [TestMethod]
    public async Task AboutUsesInjectedVersionAndRefreshesWhenLanguageChanges()
    {
        await using var preferences = await CreateLocalizedPreferencesAsync();
        using var viewModel = new AboutViewModel(
            preferences,
            "1.2.3",
            () => { },
            () => { },
            areLicensesAvailable: true);

        Assert.AreEqual("About", viewModel.Title);
        Assert.AreEqual("Password Manager Local Demo", viewModel.ApplicationName);
        StringAssert.Contains(viewModel.DemoLimitsNotice, "20 saved passwords");
        Assert.AreEqual("Version 1.2.3", viewModel.VersionText);
        Assert.IsTrue(viewModel.AreLicensesAvailable);
        Assert.AreEqual("https://github.com/LeventeBaba/PasswordManagerLocal/blob/Demo/Docs/Privacy/PrivacyPolicy.en.md",
            viewModel.OnlinePrivacyPolicyUri.AbsoluteUri);

        var result = await preferences.SetLanguageAsync(AppLanguage.Hungarian);

        Assert.IsTrue(result.IsSuccess);
        Assert.AreEqual("Névjegy", viewModel.Title);
        StringAssert.Contains(viewModel.DemoLimitsNotice, "20 jelszó");
        Assert.AreEqual("Verzió: 1.2.3", viewModel.VersionText);
        Assert.AreEqual("https://github.com/LeventeBaba/PasswordManagerLocal/blob/Demo/Docs/Privacy/PrivacyPolicy.hu.md",
            viewModel.OnlinePrivacyPolicyUri.AbsoluteUri);
    }

    [TestMethod]
    public async Task AboutReleaseNotesFollowSelectionAndLanguage()
    {
        await using var preferences = await CreateLocalizedPreferencesAsync();
        using var viewModel = new AboutViewModel(preferences, "1.1.0", () => { }, () => { }, true);

        Assert.Contains("1.1.0", viewModel.ReleaseVersions);
        Assert.IsEmpty(viewModel.ReleaseNoteSections);

        viewModel.SelectedReleaseVersion = "1.1.0";
        Assert.AreEqual("Release notes", viewModel.ReleaseNotesTitle);
        Assert.AreEqual("Upgrading from 1.0.0", viewModel.ReleaseNoteSections[0].Heading);
        var englishItems = viewModel.ReleaseNoteSections.SelectMany(section => section.Items).ToArray();

        var changedProperties = new List<string?>();
        viewModel.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);
        Assert.IsTrue((await preferences.SetLanguageAsync(AppLanguage.Hungarian)).IsSuccess);

        Assert.AreEqual("1.1.0", viewModel.SelectedReleaseVersion);
        Assert.AreEqual("Kiadási megjegyzések", viewModel.ReleaseNotesTitle);
        Assert.AreEqual("Frissítés az 1.0.0-s verzióról", viewModel.ReleaseNoteSections[0].Heading);
        Assert.Contains(nameof(AboutViewModel.ReleaseNoteSections), changedProperties);
        var hungarianItems = viewModel.ReleaseNoteSections.SelectMany(section => section.Items).ToArray();
        Assert.HasCount(englishItems.Length, hungarianItems);
        Assert.IsTrue(englishItems.Zip(hungarianItems).All(pair => pair.First != pair.Second));

        viewModel.SelectedReleaseVersion = null;
        Assert.IsEmpty(viewModel.ReleaseNoteSections);
    }

    [TestMethod]
    public async Task LicenseListFiltersPackageNamesWithoutNetworkOrUserData()
    {
        await using var preferences = await CreateLocalizedPreferencesAsync();
        using var viewModel = new ThirdPartyLicensesViewModel(
            preferences,
            ThirdPartyNoticeCatalogLoader.Load(),
            () => { },
            _ => { });

        viewModel.SearchText = "ZXing.Net.Bindings.SkiaSharp";

        Assert.AreEqual(1, viewModel.FilteredItems.Count);
        Assert.AreEqual("ZXing.Net", viewModel.FilteredItems[0].Name);
        Assert.IsTrue(viewModel.HasResults);

        viewModel.SearchText = "not-a-real-package";

        Assert.IsTrue(viewModel.HasNoResults);
    }

    [TestMethod]
    public async Task LicenseDetailExposesCompleteOfflineNotice()
    {
        await using var preferences = await CreateLocalizedPreferencesAsync();
        using var viewModel = new ThirdPartyLicenseDetailViewModel(preferences, () => { });
        var notice = ThirdPartyNoticeCatalogLoader.Load().Notices
            .Single(item => item.Id == "sqlite3mc-bindings");

        viewModel.SetNotice(notice);

        Assert.AreEqual("SQLite3 Multiple Ciphers .NET bindings", viewModel.Title);
        Assert.AreEqual("MIT", viewModel.LicenseExpression);
        Assert.IsTrue(viewModel.LicenseText.Contains("Permission is hereby granted", StringComparison.Ordinal));
        Assert.IsTrue(viewModel.SourceUri?.Scheme == Uri.UriSchemeHttps);
        Assert.AreEqual(3, viewModel.PackageLinks.Count);
        Assert.AreEqual(
            "https://www.nuget.org/packages/SQLite3MC.PCLRaw.bundle/2.8.0",
            viewModel.PackageLinks[0].PackagePageUri.AbsoluteUri);
        Assert.IsTrue(viewModel.PackageLinks.All(item => item.SourceUri.Scheme == Uri.UriSchemeHttps));
    }

    private static Task<PasswordManagerLocal.Common.Frontend.Services.UiPreferencesService>
        CreateLocalizedPreferencesAsync() =>
        TestUiPreferencesFactory.CreateAsync(
            resourceLoader: new ShippedLocalizationLoader());
}
