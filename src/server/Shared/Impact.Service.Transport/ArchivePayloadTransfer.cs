using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace Impact.Persistence.Contracts;

public sealed class ArchiveFrozenMessage
{
    private readonly byte[] payload;
    private readonly ArchiveEnvelope template;
    private readonly Guid transfer = Guid.NewGuid();
    private readonly int pieceBytes;
    private readonly string hash;
    private readonly bool fragmented;
    public int PayloadBytes => payload.Length;
    public int FrameCount => fragmented ? (payload.Length + pieceBytes - 1) / pieceBytes : 1;

    public ArchiveFrozenMessage(ArchiveEnvelope message, ArchiveProtocolLimits limits)
    {
        ArchiveValidation.ValidateEnvelope(message, limits);
        template = message with { Payload = default };
        payload = ArchiveJson.Canonicalize(message.Payload, limits);
        hash = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
        // Base64 expands pieces by 4/3; leave a bounded envelope/metadata margin.
        pieceBytes = Math.Min(256 * 1024, Math.Max(256, (limits.MaximumFrameBytes - 2048) * 3 / 4));
        fragmented = payload.Length + 1024 > limits.MaximumFrameBytes;
    }

    public ArchiveEnvelope Frame(int index, ArchiveProtocolLimits limits)
    {
        if (index < 0 || index >= FrameCount) throw new ArgumentOutOfRangeException(nameof(index));
        if (!fragmented) return template with { Payload = ArchiveJson.Parse(payload, limits) };
        var offset = index * pieceBytes;
        var piece = payload.AsSpan(offset, Math.Min(pieceBytes, payload.Length - offset)).ToArray();
        return template with
        {
            Kind = ArchiveMessageKind.PayloadChunk,
            Payload = ArchiveJson.ToElement(new ArchivePayloadChunk(transfer, template.Kind, payload.Length,
                index, FrameCount, hash, piece), limits)
        };
    }
}

// One reassembler per authenticated TCP session. Admission reserves the complete
// announced length before allocation. A partial request never reaches PG.
public sealed class ArchivePayloadReassembler : IDisposable
{
    private sealed class Transfer(ArchiveEnvelope envelope, ArchivePayloadChunk piece)
    {
        public ArchiveEnvelope Envelope { get; } = envelope with { Payload = default };
        public ArchivePayloadChunk First { get; } = piece with { Bytes = [] };
        public byte[] Buffer { get; } = new byte[piece.TotalBytes];
        public long Started { get; } = Stopwatch.GetTimestamp();
        public int Offset;
        public int Next;
    }
    private sealed class Rejected(ArchiveEnvelope envelope, ArchivePayloadChunk piece)
    {
        public ArchiveEnvelope Envelope { get; } = envelope with { Payload = default };
        public ArchivePayloadChunk First { get; } = piece with { Bytes = [] };
        public long Started { get; } = Stopwatch.GetTimestamp();
        public int Next = 1;
        public int Bytes = piece.Bytes.Length;
    }
    private readonly Dictionary<Guid, Transfer> transfers = new();
    private readonly Dictionary<Guid, Rejected> rejected = new();
    private readonly int maximumTransfers;
    private readonly long maximumBytes;
    private readonly int maximumAgeMilliseconds;
    private long retainedBytes;

    public ArchivePayloadReassembler(int maximumTransfers = 64, long maximumBytes = 64L * 1024 * 1024,
        int maximumAgeMilliseconds = 30000)
    {
        if (maximumTransfers is < 1 or > 1024 || maximumBytes is < 1024 or > 256L * 1024 * 1024
            || maximumAgeMilliseconds is < 1 or > 300000)
            throw new ArgumentOutOfRangeException(nameof(maximumTransfers));
        this.maximumTransfers = maximumTransfers;
        this.maximumBytes = maximumBytes;
        this.maximumAgeMilliseconds = maximumAgeMilliseconds;
    }

    public long RetainedBytes => retainedBytes;

    public ArchiveEnvelope? Accept(ArchiveEnvelope envelope, ArchiveProtocolLimits limits)
    {
        Expire();
        if (envelope.Kind != ArchiveMessageKind.PayloadChunk) return envelope;
        var piece = ArchiveJson.Deserialize<ArchivePayloadChunk>(envelope.Payload, limits);
        ArchivePayloadChunk.Validate(piece, limits);
        if (rejected.TryGetValue(piece.TransferId, out var refusal))
        {
            RequireUnchanged(envelope, piece, refusal.Envelope, refusal.First, refusal.Next);
            if (piece.Bytes.Length > refusal.First.TotalBytes - refusal.Bytes)
                throw new ArchiveProtocolException(ArchiveFailureCode.Conflict, "Rejected Archive transfer exceeds its announced length.");
            refusal.Bytes += piece.Bytes.Length;
            if (++refusal.Next == refusal.First.ChunkCount) rejected.Remove(piece.TransferId);
            return null;
        }
        if (!transfers.TryGetValue(piece.TransferId, out var transfer))
        {
            if (piece.ChunkIndex != 0)
                throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "Archive transfer must begin with its first piece.");
            if (transfers.Count >= maximumTransfers || piece.TotalBytes > maximumBytes - retainedBytes)
            {
                // Keep only bounded metadata so the remaining fair chunks can be
                // discarded after a Busy response without disconnecting other owners.
                if (piece.ChunkCount > 1)
                {
                    if (rejected.Count >= maximumTransfers)
                        throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "Archive rejected-transfer metadata capacity is exhausted.");
                    rejected.Add(piece.TransferId, new(envelope, piece));
                }
                throw new ArchiveProtocolException(ArchiveFailureCode.Busy, "Archive transfer cannot reserve its complete bounded payload.");
            }
            transfers.Add(piece.TransferId, transfer = new(envelope, piece));
            retainedBytes += piece.TotalBytes;
        }
        var first = transfer.First;
        RequireUnchanged(envelope, piece, transfer.Envelope, first, transfer.Next);
        if (piece.Bytes.Length > transfer.Buffer.Length - transfer.Offset)
            throw new ArchiveProtocolException(ArchiveFailureCode.Conflict, "Archive transfer identity, order or content changed.");
        piece.Bytes.CopyTo(transfer.Buffer, transfer.Offset);
        transfer.Offset += piece.Bytes.Length;
        transfer.Next++;
        if (transfer.Next != first.ChunkCount) return null;
        transfers.Remove(piece.TransferId);
        retainedBytes -= first.TotalBytes;
        if (transfer.Offset != first.TotalBytes
            || Convert.ToHexString(SHA256.HashData(transfer.Buffer)).ToLowerInvariant() != first.PayloadSha256)
            throw new ArchiveProtocolException(ArchiveFailureCode.Conflict, "Archive reassembled payload length or hash differs.");
        var complete = transfer.Envelope with { Kind = first.MessageKind, Payload = ArchiveJson.Parse(transfer.Buffer, limits),
            RetainedPayloadBytes = first.TotalBytes };
        ArchiveValidation.ValidateEnvelope(complete, limits);
        return complete;
    }

    private static void RequireUnchanged(ArchiveEnvelope envelope, ArchivePayloadChunk piece,
        ArchiveEnvelope original, ArchivePayloadChunk first, int next)
    {
        if (envelope.CorrelationId != original.CorrelationId || envelope.GameInstanceId != original.GameInstanceId
            || envelope.TransportSessionId != original.TransportSessionId || envelope.ArchiveInstanceId != original.ArchiveInstanceId
            || envelope.RecoveryGameInstanceId != original.RecoveryGameInstanceId || piece.MessageKind != first.MessageKind
            || piece.TotalBytes != first.TotalBytes || piece.ChunkCount != first.ChunkCount
            || piece.PayloadSha256 != first.PayloadSha256 || piece.ChunkIndex != next)
            throw new ArchiveProtocolException(ArchiveFailureCode.Conflict, "Archive transfer identity, order or content changed.");
    }

    public void Expire()
    {
        var expired = transfers.Where(pair => Stopwatch.GetElapsedTime(pair.Value.Started).TotalMilliseconds
            >= maximumAgeMilliseconds).Select(pair => pair.Key).ToArray();
        foreach (var key in expired)
        {
            retainedBytes -= transfers[key].First.TotalBytes;
            transfers.Remove(key);
        }
        foreach (var key in rejected.Where(pair => Stopwatch.GetElapsedTime(pair.Value.Started).TotalMilliseconds
            >= maximumAgeMilliseconds).Select(pair => pair.Key).ToArray()) rejected.Remove(key);
        if (expired.Length != 0)
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "Incomplete Archive transfer exceeded its deadline.");
    }

    public void Dispose() { transfers.Clear(); rejected.Clear(); retainedBytes = 0; }
}
