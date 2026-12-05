using System.Buffers;
using System.Buffers.Binary;

namespace Impact.Service.Transport;

public enum TransportFrameFailure { InvalidLength, IncompleteFrame }
public sealed class TransportFrameException(TransportFrameFailure failure) : IOException("The transport frame is invalid or incomplete.")
{ public TransportFrameFailure Failure { get; } = failure; }

// The one shared framing implementation. Each connection supplies its own
// unique reader/writer and limits; this class has no listener or shared lock.
public static class LengthPrefixedFrameCodec
{
    public const int HeaderBytes = sizeof(int);
    public static async ValueTask<byte[]?> ReadAsync(Stream stream, int maximumBytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (maximumBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maximumBytes));
        var header = new byte[HeaderBytes];
        var first = await stream.ReadAsync(header, cancellationToken).ConfigureAwait(false);
        if (first == 0) return null;
        await ReadRemainingAsync(stream, header.AsMemory(first), cancellationToken).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadInt32BigEndian(header);
        if (length <= 0 || length > maximumBytes) throw new TransportFrameException(TransportFrameFailure.InvalidLength);
        var body = new byte[length];
        await ReadRemainingAsync(stream, body, cancellationToken).ConfigureAwait(false);
        return body;
    }
    public static async ValueTask WriteAsync(Stream stream, ReadOnlyMemory<byte> body, int maximumBytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (body.Length <= 0 || body.Length > maximumBytes) throw new TransportFrameException(TransportFrameFailure.InvalidLength);
        // Ordinary RPC/control messages should reach the socket in one write,
        // rather than sending a separate four-byte packet before every body.
        // Keep large captures on the no-copy path and bound the pooled scratch
        // to one small frame owned only by this connection's single writer.
        if (body.Length <= 64 * 1024 - HeaderBytes)
        {
            var frameLength = body.Length + HeaderBytes;
            var frame = ArrayPool<byte>.Shared.Rent(frameLength);
            try
            {
                BinaryPrimitives.WriteInt32BigEndian(frame, body.Length);
                body.CopyTo(frame.AsMemory(HeaderBytes, body.Length));
                await stream.WriteAsync(frame.AsMemory(0, frameLength), cancellationToken).ConfigureAwait(false);
            }
            finally { ArrayPool<byte>.Shared.Return(frame); }
            return;
        }
        var header = new byte[HeaderBytes];
        BinaryPrimitives.WriteInt32BigEndian(header, body.Length);
        await stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(body, cancellationToken).ConfigureAwait(false);
    }
    private static async ValueTask ReadRemainingAsync(Stream stream, Memory<byte> destination, CancellationToken cancellationToken)
    {
        while (!destination.IsEmpty)
        {
            var read = await stream.ReadAsync(destination, cancellationToken).ConfigureAwait(false);
            if (read == 0) throw new TransportFrameException(TransportFrameFailure.IncompleteFrame);
            destination = destination[read..];
        }
    }
}
