using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Responses.Devices;
using PasswordManagerLocal.Common.Core.Abstractions.Endpoints;
using PasswordManagerLocal.Common.Frontend.ViewModels.Pages.Profile;

namespace PasswordManagerLocal.Common.Tests.Frontend.ViewModels;

public class SyncEndpoints : DispatchProxy
{
    private readonly Guid _localId = Guid.NewGuid();
    private readonly Guid _remoteId = Guid.NewGuid();
    public Dictionary<Guid, bool> Local { get; } = [];
    private Dictionary<Guid, bool> Remote { get; } = [];
    public bool InitialState { get; set; } = true;
    public bool FailWrite { get; set; }
    public bool CommitBeforeFailure { get; set; }
    public bool FailLocalRead { get; set; }
    public bool FailListAfterWrite { get; set; }
    public int Writes => LocalWrites + RemoteWrites;
    public int LocalWrites { get; private set; }
    public int RemoteWrites { get; private set; }
    public int LocalReads { get; private set; }
    public int GlobalReads { get; private set; }
    public Guid LastWriteToken { get; private set; }
    public TaskCompletionSource WriteEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource? WriteRelease { get; set; }
    public Task? NextLocalReadRelease { get; set; }
    public Task? NextListReadRelease { get; set; }

    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        var token = args?.FirstOrDefault() is Guid value ? value : Guid.Empty;
        switch (method?.Name)
        {
            case nameof(IEndpoints.GetUserDevicesAsync):
                var snapshot = new UserDeviceInfoResponse[]
                {
                    new() { DeviceId = _localId, IsCurrentDevice = true, IsSyncOn = State(Local, token), Name = "This device" },
                    new() { DeviceId = _remoteId, IsSyncOn = State(Remote, token), Name = "Other device" }
                };
                var listRelease = NextListReadRelease;
                NextListReadRelease = null;
                return ReadListAsync(snapshot, listRelease);
            case nameof(IEndpoints.GetLocalUserSyncOnAsync):
                LocalReads++;
                var localRelease = NextLocalReadRelease;
                NextLocalReadRelease = null;
                return ReadLocalAsync(State(Local, token), localRelease);
            case nameof(IEndpoints.GetLocalDeviceInfoAsync):
                GlobalReads++;
                return Task.FromResult(new LocalDeviceInfoResponse { DeviceId = _localId, IsSyncOn = true });
            case nameof(IEndpoints.SetLocalUserSyncOnAsync):
                LocalWrites++;
                return SaveAsync(Local, token, (bool)args![1]!);
            case nameof(IEndpoints.SetUserDeviceSyncOnAsync):
                RemoteWrites++;
                Assert.AreEqual(_remoteId, (Guid)args![1]!);
                return SaveAsync(Remote, token, (bool)args[2]!);
            default: throw new NotSupportedException(method?.Name);
        }
    }


    private bool State(Dictionary<Guid, bool> settings, Guid token) => settings.GetValueOrDefault(token, InitialState);


    private async Task SaveAsync(Dictionary<Guid, bool> settings, Guid token, bool enabled)
    {
        LastWriteToken = token;
        WriteEntered.TrySetResult();
        if (WriteRelease is not null) await WriteRelease.Task;
        if (!FailWrite || CommitBeforeFailure) settings[token] = enabled;
        if (FailWrite) throw new InvalidOperationException("Simulated synchronization save failure.");
    }


    private async Task<bool> ReadLocalAsync(bool value, Task? release)
    {
        if (release is not null) await release;
        if (FailLocalRead) throw new InvalidOperationException("Simulated read-back failure.");
        return value;
    }


    private async Task<IReadOnlyList<UserDeviceInfoResponse>> ReadListAsync(UserDeviceInfoResponse[] snapshot, Task? release)
    {
        if (release is not null) await release;
        if (FailListAfterWrite && Writes > 0) throw new InvalidOperationException("Simulated list reload failure.");
        return snapshot;
    }
}
