using PasswordManagerLocal.Common.Core.Models.Preferences;
using PasswordManagerLocal.Common.Core.Preferences;
using System.Globalization;

namespace PasswordManagerLocal.Common.Tests.Preferences;

[TestClass]
[DoNotParallelize]
public sealed class ApplicationPreferencesDefaultsTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("en-US", "en-US", false)]
    [DataRow("hu-HU", "en-US", true)]
    [DataRow("en-US", "hu-HU", true)]
    public void DefaultsFollowCultureAndRegionAndUseDarkTheme(
        string cultureName,
        string uiCultureName,
        bool hungarianCulture)
    {
        var region = RegionInfo.CurrentRegion.TwoLetterISORegionName;
        TestContext.WriteLine($"Process region: {region}, culture under test: {cultureName}, UI culture under test: {uiCultureName}");
        var expectedRegion = Environment.GetEnvironmentVariable("PML_TEST_EXPECTED_REGION");
        if (!string.IsNullOrEmpty(expectedRegion))
            Assert.AreEqual(expectedRegion, region, "The test process must use the requested Windows region.");

        var expectedLanguage = hungarianCulture || region == "HU" ? AppLanguage.Hungarian : AppLanguage.English;
        var originalCulture = CultureInfo.CurrentCulture;
        var originalUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(uiCultureName);

            var defaults = ApplicationPreferencesDefaults.Create();

            Assert.AreEqual(ApplicationPreferences.CurrentSchemaVersion, defaults.SchemaVersion);
            Assert.AreEqual(expectedLanguage, defaults.Language);
            Assert.AreEqual(AppThemeId.Dark, defaults.Theme);
            Assert.IsTrue(defaults.InterfaceAnimationsEnabled);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUiCulture;
        }
    }
}
