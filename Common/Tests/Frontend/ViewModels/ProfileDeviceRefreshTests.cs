using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Models.Preferences;
using PasswordManagerLocal.Common.Core.Responses.Devices;
using PasswordManagerLocal.Common.Core.Abstractions.Endpoints;
using PasswordManagerLocal.Common.Frontend.ViewModels.Pages.Profile;
using PasswordManagerLocal.Common.Tests.Fakes.Preferences;

namespace PasswordManagerLocal.Common.Tests.Frontend.ViewModels;

[TestClass]
public sealed class ProfileDeviceRefreshTests
{
    [TestMethod]
    public async Task DeviceLoadsAndReloadsUseOnlyTheCachedQuery()
    {
        var endpoints = DispatchProxy.Create<IEndpoints, RecordingDeviceEndpoints>();
        var recording = (RecordingDeviceEndpoints)(object)endpoints;
        await using var uiPreferences = await TestUiPreferencesFactory.CreateAsync();
        using var viewModel = new ProfileViewModel(uiPreferences, endpoints, () => Task.FromResult(true), () => Task.CompletedTask);
        viewModel.SetSessionToken(Guid.NewGuid());

        Assert.IsTrue(await viewModel.EnsureDevicesLoadedAsync());
        Assert.AreEqual(1, recording.CachedReadCalls);

        Assert.IsTrue(await viewModel.RefreshLoadedDevicesAsync());
        Assert.AreEqual(2, recording.CachedReadCalls);
    }
}
