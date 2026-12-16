using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;

using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Internal.Revocation;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

internal sealed class RecordingPendingSyncActivationService : IPendingSyncActivationService
{
    public List<Guid> DeviceIds { get; } = [];
    public void ActivateDevices(IReadOnlyList<Device> devices) => DeviceIds.AddRange(devices.Select(device => device.Id));


    public Task ActivatePendingAsync(CancellationToken ct = default) => Task.CompletedTask;
}
