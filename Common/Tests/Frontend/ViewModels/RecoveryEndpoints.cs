using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Responses;
using PasswordManagerLocal.Common.Core.Responses.Devices;
using PasswordManagerLocal.Common.Core.Abstractions.Endpoints;
using PasswordManagerLocal.Common.Frontend.ViewModels.Pages.Profile;

namespace PasswordManagerLocal.Common.Tests.Frontend.ViewModels;

public class RecoveryEndpoints : DispatchProxy
{
    public int ConfirmCalls { get; private set; }
    public Guid LastToken { get; private set; }
    public string? LastPlanId { get; private set; }
    public byte[]? SentPassword { get; private set; }
    public byte[]? BorrowedPassword { get; private set; }
    public Exception? ConfirmationException { get; set; }
    public SelfDiagnosticsResultResponse ConfirmationResult { get; set; } = new()
    {
        Healthy = true, RepairedCount = 1, Findings = ["ConfirmedHistoryRecovery"], RecoveryJournalId = Guid.NewGuid()
    };
    private readonly Guid _deviceId = Guid.NewGuid();
    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        switch (method?.Name)
        {
            case nameof(IEndpoints.GetUserDevicesAsync):
                return Task.FromResult<IReadOnlyList<UserDeviceInfoResponse>>([new()
                {
                    DeviceId = _deviceId, Name = "This device", IsCurrentDevice = true, IsSyncOn = true
                }]);
            case nameof(IEndpoints.RunSelfDiagnosticsAndRepairAsync):
                return Task.FromResult(new SelfDiagnosticsResultResponse
                {
                    Healthy = false, RecoveryPlanId = new string('A', 64),
                    RecoveryRisks = ["RecoveryRiskOtherDevices"], RecoveryAffectedDevices = 1
                });
            case nameof(IEndpoints.ConfirmSelfDiagnosticsRepairAsync):
                ConfirmCalls++; LastToken = (Guid)args![0]!; LastPlanId = (string)args[1]!;
                BorrowedPassword = (byte[])args[2]!;
                SentPassword = BorrowedPassword.ToArray();
                return ConfirmationException is { } error
                    ? Task.FromException<SelfDiagnosticsResultResponse>(error)
                    : Task.FromResult(ConfirmationResult);
            default: throw new NotSupportedException(method?.Name);
        }
    }
}
