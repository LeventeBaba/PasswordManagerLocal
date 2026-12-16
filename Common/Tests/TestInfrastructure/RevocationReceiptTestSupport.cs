using PasswordManagerLocal.Common.Backend.Models;

namespace PasswordManagerLocal.Common.Tests.TestInfrastructure;

internal static class RevocationReceiptTestSupport
{
    internal static async Task<RevocationDeliverySnapshot> SnapshotAsync(RevocationDeliveryNode node, Guid id) =>
        (await node.Delivery.GetSnapshotsAsync()).Single(s => s.OperationId == id);


    internal static async Task TransferAsync(RevocationDeliveryNode from, RevocationDeliveryNode to, Guid operation)
    {
        var payloads = (await from.Db.RevocationReceipts.ListAsync(operation)).OrderBy(r => r.Kind == RevocationReceiptKind.AppliedReceiptStored)
            .Select(r => r.Payload).ToArray();
        foreach (var batch in payloads.Chunk(PasswordManagerLocal.Common.Backend.Constants.SyncConstants.MaxRevocationReceiptsPerCall))
            await to.Receipts.StoreAsync(batch, new HashSet<Guid> { operation });
    }
}
