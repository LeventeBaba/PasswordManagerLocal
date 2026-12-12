using PasswordManagerLocal.Common.Backend.Constants;

namespace PasswordManagerLocal.Common.Backend.Sync.Tcp;

internal static class SyncDeltaRelayReader
{
    internal static async Task<IReadOnlyList<NetworkDelta>> ReadAsync(
        Stream stream,
        SyncTcpMessageType endFrame,
        int maxDeltas,
        string relayName,
        CancellationToken ct)
    {
        var deltas = new List<NetworkDelta>();
        long totalBytes = 0;
        while (true)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(SyncConstants.SyncTcpIdleTimeoutSeconds));
            var frame = await SyncTcpFrameIo.ReadAsync(stream, timeout.Token)
                ?? throw new EndOfStreamException();
            if (frame.Type == endFrame)
                break;
            if (frame.Type == SyncTcpMessageType.Error)
            {
                var error = frame.Parse(SyncError.Parser);
                throw new InvalidDataException(string.IsNullOrWhiteSpace(error.Message) ? error.Code : error.Message);
            }
            if (frame.Type != SyncTcpMessageType.DeltaChunk)
                throw new InvalidDataException($"Unexpected frame in the {relayName} relay stream.");

            if (deltas.Count >= maxDeltas)
                throw new InvalidDataException($"The remote {relayName} relay stream contains too many deltas.");

            var delta = DeltaMapping.FromProto(frame.Parse(DeltaChunk.Parser));
            totalBytes += delta.Payload.Length;
            if (totalBytes > SyncConstants.MaxIncomingDeltaTotalBytesPerCall)
                throw new InvalidDataException($"The remote {relayName} relay stream is too large.");
            deltas.Add(delta);
        }

        return deltas;
    }
}
