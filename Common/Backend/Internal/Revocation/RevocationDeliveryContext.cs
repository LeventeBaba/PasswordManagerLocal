using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Sync;

namespace PasswordManagerLocal.Common.Backend.Services;

internal sealed record RevocationDeliveryContext(UserControlOperationEnvelope Operation, UserMembershipAuthorization[] Required,
    IReadOnlyList<StoredRevocationReceipt> Receipts, IReadOnlyList<RevocationEvidenceDebt> Debts);
