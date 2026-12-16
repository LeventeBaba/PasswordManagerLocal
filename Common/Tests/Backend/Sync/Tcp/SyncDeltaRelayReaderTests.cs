using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Sync.Tcp;

namespace PasswordManagerLocal.Common.Tests.Backend.Sync.Tcp;

[TestClass]
public sealed class SyncDeltaRelayReaderTests
{
    [TestMethod]
    [DataRow(SyncTcpMessageType.UserSnapshotRelayEnd)]
    [DataRow(SyncTcpMessageType.UserControlOperationRelayEnd)]
    public async Task ReadAsync_AcceptsDeltaAndExpectedEnd(SyncTcpMessageType endFrame)
    {
        using var stream = new MemoryStream();
        var ct = CancellationToken.None;
        var payload = new byte[] { 1, 2, 3 };
        await SyncTcpFrameIo.WriteAsync(stream, SyncTcpMessageType.DeltaChunk,
            new DeltaChunk { Payload = ByteString.CopyFrom(payload) }, ct);
        await SyncTcpFrameIo.WriteAsync(stream, endFrame, ct);
        stream.Position = 0;

        var deltas = await SyncDeltaRelayReader.ReadAsync(stream, endFrame, 1, "test", ct);

        CollectionAssert.AreEqual(payload, deltas.Single().Payload);
    }


    [TestMethod]
    public async Task ReadAsync_RejectsEndFrameForAnotherRelay()
    {
        using var stream = new MemoryStream();
        var ct = CancellationToken.None;
        await SyncTcpFrameIo.WriteAsync(stream, SyncTcpMessageType.UserControlOperationRelayEnd, ct);
        stream.Position = 0;

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            SyncDeltaRelayReader.ReadAsync(stream, SyncTcpMessageType.UserSnapshotRelayEnd, 1, "user snapshot", ct));
    }


    [TestMethod]
    public async Task ReadAsync_RejectsDeltasAboveTheCountLimit()
    {
        using var stream = new MemoryStream();
        var ct = CancellationToken.None;
        await SyncTcpFrameIo.WriteAsync(stream, SyncTcpMessageType.DeltaChunk, new DeltaChunk(), ct);
        await SyncTcpFrameIo.WriteAsync(stream, SyncTcpMessageType.DeltaChunk, new DeltaChunk(), ct);
        await SyncTcpFrameIo.WriteAsync(stream, SyncTcpMessageType.UserSnapshotRelayEnd, ct);
        stream.Position = 0;

        var failure = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            SyncDeltaRelayReader.ReadAsync(stream, SyncTcpMessageType.UserSnapshotRelayEnd, 1, "user snapshot", ct));

        StringAssert.Contains(failure.Message, "contains too many deltas");
    }
}
