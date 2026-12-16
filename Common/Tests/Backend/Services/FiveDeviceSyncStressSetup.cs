using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Security.Cryptography;
using System.Text;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

public sealed class FiveDeviceSyncStressSetup(string username) : IAsyncDisposable
{
    public string Username { get; } = username;
    public List<SyncStressDevice> Devices { get; } = [];

    public void SetLinks(IEnumerable<(int A, int B)> links)
    {
        foreach (var device in Devices)
            device.Host.Transport.Disconnect();
        foreach (var (a, b) in links)
        {
            Devices[a].Host.ConnectTo(Devices[b].Host);
            Devices[b].Host.ConnectTo(Devices[a].Host);
        }
    }


    public async Task RestartAsync(int index)
    {
        var device = Devices[index];
        device.Host = await device.Host.RestartAsync();
        device.Token = await device.Host.Endpoints.LoginAsync(device.Host.CreateLoginRequest(Username));
        await device.Host.ActivateImportedSynchronizationAsync();
    }


    public async ValueTask DisposeAsync()
    {
        foreach (var device in Devices)
            device.Host.Transport.Disconnect();
        foreach (var device in Devices.AsEnumerable().Reverse())
            await device.Host.DisposeAsync();
    }
}
