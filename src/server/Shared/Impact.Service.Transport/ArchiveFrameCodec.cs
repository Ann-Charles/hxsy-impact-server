using Impact.Service.Transport;

namespace Impact.Persistence.Contracts;

public static class ArchiveFrameCodec
{
    public const int HeaderBytes = LengthPrefixedFrameCodec.HeaderBytes;
    public static async ValueTask<ArchiveEnvelope?> ReadAsync(Stream stream,
        ArchiveProtocolLimits? limits = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var configured = ArchiveJson.RequireLimits(limits);
        byte[]? body;
        try { body = await LengthPrefixedFrameCodec.ReadAsync(stream, configured.MaximumFrameBytes, cancellationToken).ConfigureAwait(false); }
        catch (TransportFrameException error)
        {
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest,
                error.Failure == TransportFrameFailure.InvalidLength
                    ? "Archive frame length is outside its configured limit." : "Archive stream ended inside a frame.");
        }
        if (body is null) return null;
        var value = ArchiveJson.Parse(body, configured);
        var envelope = ArchiveJson.Deserialize<ArchiveEnvelope>(value, configured);
        ArchiveValidation.ValidateEnvelope(envelope, configured);
        return envelope with { RetainedPayloadBytes = body.Length };
    }
    public static async ValueTask WriteAsync(Stream stream, ArchiveEnvelope envelope,
        ArchiveProtocolLimits? limits = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var configured = ArchiveJson.RequireLimits(limits);
        ArchiveValidation.ValidateEnvelope(envelope, configured);
        var body = ArchiveJson.Serialize(envelope, configured.MaximumFrameBytes, configured);
        await LengthPrefixedFrameCodec.WriteAsync(stream, body, configured.MaximumFrameBytes, cancellationToken).ConfigureAwait(false);
    }
}
