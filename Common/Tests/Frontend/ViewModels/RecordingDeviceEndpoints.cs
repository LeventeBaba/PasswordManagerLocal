using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Responses.Devices;
using PasswordManagerLocal.Common.Core.Abstractions.Endpoints;
using PasswordManagerLocal.Common.Frontend.ViewModels.Pages.Profile;

namespace PasswordManagerLocal.Common.Tests.Frontend.ViewModels;

public class RecordingDeviceEndpoints : DispatchProxy
{
    public int CachedReadCalls { get; private set; }
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        switch (targetMethod?.Name)
        {
            case nameof(IEndpoints.GetUserDevicesAsync):
                CachedReadCalls++;
                return Task.FromResult<IReadOnlyList<UserDeviceInfoResponse>>([]);
            default:
                throw new NotSupportedException($"Unexpected endpoint call: {targetMethod?.Name}.");
        }
    }
}
