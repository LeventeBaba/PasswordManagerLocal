using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Responses.Enrollment;
using PasswordManagerLocal.Common.Core.Abstractions.Endpoints;

namespace PasswordManagerLocal.Common.Tests.Frontend.ViewModels;

public class EnrollmentStatusEndpoints : DispatchProxy
{
    public DeviceEnrollmentStatusResponse StatusResponse { get; set; } = new() { State = DeviceEnrollmentState.Waiting };
    public int StatusCalls { get; private set; }
    public int CancelCalls { get; private set; }
    public TaskCompletionSource StatusCall { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource CancelCall { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        switch (targetMethod?.Name)
        {
            case nameof(IEndpoints.GetDeviceEnrollmentStatusAsync):
                StatusCalls++;
                StatusCall.TrySetResult();
                return Task.FromResult(StatusResponse);
            case nameof(IEndpoints.CancelDeviceEnrollmentAsync):
                CancelCalls++;
                CancelCall.TrySetResult();
                return Task.CompletedTask;
            default:
                throw new NotSupportedException($"Unexpected endpoint call: {targetMethod?.Name}.");
        }
    }
}
