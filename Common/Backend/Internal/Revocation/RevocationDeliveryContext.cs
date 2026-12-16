using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Sync.ControlOperations;

namespace PasswordManagerLocal.Common.Backend.Internal.Revocation;

internal sealed record RevocationDeliveryContext(UserControlOperationEnvelope Operation, UserMembershipAuthorization[] Required,
    IReadOnlyList<StoredRevocationReceipt> Receipts, IReadOnlyList<RevocationEvidenceDebt> Debts);
