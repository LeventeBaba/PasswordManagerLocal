using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Abstractions.Endpoints;
using PasswordManagerLocal.Common.Core.Preferences;
using PasswordManagerLocal.Common.Frontend.ViewModels.Auth;
using PasswordManagerLocal.Common.Tests.Fakes.Preferences;

namespace PasswordManagerLocal.Common.Tests.Frontend.ViewModels;

[TestClass]
public sealed class SingleUserModePresentationTests
{
    [TestMethod]
    public async Task TogglingTheSavedPreferenceUpdatesTheExistingLoginModel()
    {
        var store = new FileSingleUserModePreferenceStore(Path.GetTempPath(), new FakeApplicationPreferencesFileSystem());
        await using var preferences = await TestUiPreferencesFactory.CreateAsync(singleUserModePreference: store);
        var endpoints = DispatchProxy.Create<IEndpoints, EnrollmentStatusEndpoints>();
        using var login = new LoginViewModel(preferences, endpoints, () => { }, _ => Task.CompletedTask);
        login.SetBackendInitialized(true);

        login.Password = "Master password";
        Assert.IsFalse(login.CanLogin);
        Assert.AreSame(login, login.UsernameEntryContent);
        login.Username = "mode-user";
        Assert.IsTrue(login.CanLogin);

        Assert.IsTrue((await preferences.SetSingleUserModeEnabledAsync(true)).IsSuccess);
        Assert.IsTrue(await store.ReadAsync());
        Assert.IsNull(login.UsernameEntryContent);
        Assert.IsFalse(login.IsUsernameEntryVisible);
        Assert.AreEqual(string.Empty, login.Username);
        Assert.AreEqual(string.Empty, login.Password);
        login.Password = "Master password";
        Assert.IsTrue(login.CanLogin);

        Assert.IsTrue((await preferences.SetSingleUserModeEnabledAsync(false)).IsSuccess);
        Assert.IsFalse(await store.ReadAsync());
        Assert.AreSame(login, login.UsernameEntryContent);
        Assert.IsFalse(login.CanLogin);
    }
}
