namespace Impact.Persistence.Contracts;

// TransferId/correlation/session describe one wire attempt only. The original
// operation/batch identity and semantic hash remain inside the unchanged payload.
public sealed record ArchivePayloadChunk(Guid TransferId, ArchiveMessageKind MessageKind, int TotalBytes,
    int ChunkIndex, int ChunkCount, string PayloadSha256, byte[] Bytes)
{
    public static void Validate(ArchivePayloadChunk chunk, ArchiveProtocolLimits limits)
    {
        if (chunk.TransferId == Guid.Empty || !Enum.IsDefined(chunk.MessageKind)
            || chunk.MessageKind is ArchiveMessageKind.PayloadChunk or ArchiveMessageKind.Hello
                or ArchiveMessageKind.HelloProof or ArchiveMessageKind.HelloChallenge or ArchiveMessageKind.HelloAccepted
            || chunk.TotalBytes is <= 0 || chunk.TotalBytes > limits.MaximumPayloadBytes
            || chunk.ChunkCount is <= 0 or > 32768 || chunk.ChunkIndex < 0 || chunk.ChunkIndex >= chunk.ChunkCount
            || chunk.Bytes is null || chunk.Bytes.Length is <= 0 or > 256 * 1024
            || chunk.Bytes.Length > chunk.TotalBytes)
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "Archive transfer metadata or piece is invalid.");
        ArchiveValidation.RequireSha256(chunk.PayloadSha256);
    }
}
