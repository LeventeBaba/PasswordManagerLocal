using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Contracts.Preferences;
using PasswordManagerLocal.Common.Preferences;
using System.Globalization;

namespace PasswordManagerLocal.Common.Tests.Preferences;

[TestClass]
[DoNotParallelize]
public sealed class ApplicationPreferencesDefaultsTests
{
    [TestMethod]
    [DataRow("en-US", "en-US", false)]
    [DataRow("hu-HU", "en-US", true)]
    [DataRow("en-US", "hu-HU", true)]
    public void DefaultsFollowCultureAndRegionAndUseDarkTheme(
        string cultureName,
        string uiCultureName,
        bool hungarianCulture)
    {
        var hungarianRegion = RegionInfo.CurrentRegion.TwoLetterISORegionName == "HU";
        var expectedLanguage = hungarianCulture || hungarianRegion ? AppLanguage.Hungarian : AppLanguage.English;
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
