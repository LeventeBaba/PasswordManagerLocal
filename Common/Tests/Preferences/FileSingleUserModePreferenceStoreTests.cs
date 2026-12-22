using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Constants;
using PasswordManagerLocal.Common.Core.Preferences;
using PasswordManagerLocal.Common.Tests.Fakes.Preferences;

namespace PasswordManagerLocal.Common.Tests.Preferences;

[TestClass]
public sealed class FileSingleUserModePreferenceStoreTests
{
    [TestMethod]
    public async Task StoreDefaultsOffAndPersistsOnlyTheDevicePreference()
    {
        var fileSystem = new FakeApplicationPreferencesFileSystem();
        var directory = Path.GetTempPath();
        var applicationConfig = Path.Combine(directory, ApplicationFileNames.ApplicationPreferencesFileName);
        fileSystem.SetFile(applicationConfig, "existing application preferences");
        var store = new FileSingleUserModePreferenceStore(directory, fileSystem);

        Assert.IsFalse(await store.ReadAsync());
        await store.WriteAsync(true);
        var reopened = new FileSingleUserModePreferenceStore(directory, fileSystem);
        Assert.IsTrue(await reopened.ReadAsync());
        await reopened.WriteAsync(false);

        Assert.IsFalse(await store.ReadAsync());
        Assert.AreEqual("existing application preferences", fileSystem.GetFile(applicationConfig));
        Assert.AreEqual(0, fileSystem.TemporaryFileCount);
    }


    [TestMethod]
    public async Task FailedReplacementAndInvalidFileHaveSafeResults()
    {
        var fileSystem = new FakeApplicationPreferencesFileSystem();
        var directory = Path.GetTempPath();
        var store = new FileSingleUserModePreferenceStore(directory, fileSystem);
        await store.WriteAsync(false);
        fileSystem.ReplaceFailure = new IOException("replacement failed");

        await Assert.ThrowsExactlyAsync<IOException>(() => store.WriteAsync(true));
        Assert.IsFalse(await store.ReadAsync());
        Assert.AreEqual(0, fileSystem.TemporaryFileCount);

        var path = Path.Combine(directory, ApplicationFileNames.SingleUserModePreferenceFileName);
        fileSystem.SetFile(path, """{"schemaVersion":2,"isEnabled":true}""");
        Assert.IsFalse(await store.ReadAsync());
    }
}
