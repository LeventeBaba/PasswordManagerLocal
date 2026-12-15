using PasswordManagerLocal.Common.Contracts.Responses;



namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Recovery;

public interface ISelfDiagnosticsService
{
    Task<SelfDiagnosticsResultResponse> RunAsync(Guid token, CancellationToken ct = default);


    Task<SelfDiagnosticsResultResponse> ConfirmRepairAsync(Guid token, string planId, byte[] masterPassword, CancellationToken ct = default);
}
