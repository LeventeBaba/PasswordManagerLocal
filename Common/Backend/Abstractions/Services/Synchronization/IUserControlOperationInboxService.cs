using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Sync.ControlOperations;

namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;

public interface IUserControlOperationInboxService
{
    Task<UserControlOperationReceiptResult> StoreAndApplyAsync(
        UserControlOperationEnvelope envelope,
        Guid transportPeerDeviceId,
        CancellationToken ct = default);


    Task<UserControlOperationReceiptResult> TryApplyStoredAsync(
        Guid operationId,
        CancellationToken ct = default);
}
