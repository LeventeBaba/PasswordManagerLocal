using PasswordManagerLocal.Common.Backend.Sync.ControlOperations;
using PasswordManagerLocal.Common.Backend.Sync.Snapshots;

namespace PasswordManagerLocal.Common.Backend.Sync;

public sealed record NetworkDeltaApplyResult(
    long AppliedTimestamp,
    UserSnapshotReceiptResult? UserSnapshotReceipt = null,
    UserControlOperationReceiptResult? UserControlOperationReceipt = null);
