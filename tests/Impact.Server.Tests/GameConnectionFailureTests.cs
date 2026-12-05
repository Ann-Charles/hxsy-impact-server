using System.Buffers.Binary;
using System.Security.Cryptography;
using Impact.Server.Protocol;

internal static class GameConnectionFailureTests
{
    // Fixed RC4 key 01..05 uses the same independently known vector as Program.TestRc4.
    // Successful payload consumes six bytes; the failed payload then consumes the next eight.
    private static readonly byte[] FirstPayload = [0x34, 0x12, 0x78, 0x56, 0x34, 0x12];
    private static readonly byte[] FailedPayload = [0x78, 0x56, 1, 2, 3, 4, 5, 6];
    private static readonly byte[] FirstWireFrame = Convert.FromHexString("0600862B1B53C42F");
    private static readonly byte[] FailedWireFrame = Convert.FromHexString("0800B871CDC1514E0F17");

    public static async Task Run()
    {
        await VerifyWriteFailure(WriteFailure.Io);
        await VerifyWriteFailure(WriteFailure.Cancellation);
        await VerifyCancellationBeforeEncryption();
    }

    private static async Task VerifyWriteFailure(WriteFailure failure)
    {
        using var cancellation = new CancellationTokenSource();
        using var stream = new FaultingDuplexStream();
        await using var connection = new GameConnection(stream);
        await connection.HandshakeAsync(CancellationToken.None);
        Require(stream.HandshakeCompleted && !connection.IsClosed, "The real RSA handshake did not establish a live connection.");
        await connection.SendAsync(FirstPayload, CancellationToken.None);
        await connection.FlushAsync();
        Require(stream.PacketWrites.Single().SequenceEqual(FirstWireFrame), "The live connection did not begin at the known RC4 stream position.");

        stream.FailNextWrite = failure;
        stream.CancelDuringWrite = failure == WriteFailure.Cancellation ? cancellation : null;
        await connection.SendAsync(FailedPayload, failure == WriteFailure.Io ? CancellationToken.None : cancellation.Token);
        await ExpectAsync<IOException>(() => connection.FlushAsync());

        Require(stream.PacketWrites.Count == 2 && stream.PacketWrites[1].SequenceEqual(FailedWireFrame),
            "Failure was not injected after framing and actual RC4 advancement.");
        Require(connection.IsClosed && stream.IsDisposed, "A failed encrypted write retained an apparently usable stream.");
        var writes = stream.WriteCalls;
        var reads = stream.ReadCalls;
        await ExpectAsync<IOException>(() => connection.SendAsync(FirstPayload, CancellationToken.None));
        await ExpectAsync<IOException>(async () => { _ = await connection.ReceiveAsync(CancellationToken.None); });
        Require(stream.WriteCalls == writes && stream.ReadCalls == reads && stream.PacketWrites.Count == 2,
            "A closed connection attempted another read or reused its advanced cipher for another write.");
    }

    private static async Task VerifyCancellationBeforeEncryption()
    {
        using var stream = new FaultingDuplexStream();
        await using var connection = new GameConnection(stream);
        await connection.HandshakeAsync(CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var writes = stream.WriteCalls;
        await ExpectAsync<OperationCanceledException>(() => connection.SendAsync(FailedPayload, cancellation.Token));
        Require(!connection.IsClosed && !stream.IsDisposed && stream.WriteCalls == writes,
            "Cancellation before acquiring the send gate advanced or invalidated the connection.");
        await connection.SendAsync(FirstPayload, CancellationToken.None);
        await connection.FlushAsync();
        Require(stream.PacketWrites.Single().SequenceEqual(FirstWireFrame),
            "A send canceled before encryption consumed RC4 bytes.");
    }

    internal enum WriteFailure { None, Io, Cancellation }

    // An in-memory peer consumes the actual public RSA hello and encrypts the five-byte key.
    // Only post-handshake packet writes are faulted; no reflection or preinstalled ciphers are used.
    internal sealed class FaultingDuplexStream : Stream
    {
        private MemoryStream incoming = new();
        public bool HandshakeCompleted { get; private set; }
        public bool IsDisposed { get; private set; }
        public int WriteCalls { get; private set; }
        public int ReadCalls { get; private set; }
        public List<byte[]> PacketWrites { get; } = [];
        public WriteFailure FailNextWrite { get; set; }
        public CancellationTokenSource? CancelDuringWrite { get; set; }
        public override bool CanRead => !IsDisposed;
        public override bool CanWrite => !IsDisposed;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            WriteCalls++;
            ObjectDisposedException.ThrowIf(IsDisposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            if (!HandshakeCompleted)
            {
                var hello = buffer.Span;
                Require(hello.Length >= 8, "RSA hello header is truncated.");
                var modulusLength = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(hello));
                var exponentLength = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(hello[4..]));
                Require(modulusLength == 256 && exponentLength > 0 && hello.Length == 8 + modulusLength + exponentLength,
                    "RSA hello did not contain the real 2048-bit public modulus and exponent.");
                using var rsa = RSA.Create();
                rsa.ImportParameters(new RSAParameters
                {
                    Modulus = hello.Slice(8, modulusLength).ToArray(),
                    Exponent = hello.Slice(8 + modulusLength, exponentLength).ToArray()
                });
                incoming.Dispose();
                incoming = new MemoryStream(rsa.Encrypt(new byte[] { 1, 2, 3, 4, 5 }, RSAEncryptionPadding.Pkcs1), writable: false);
                HandshakeCompleted = true;
                return ValueTask.CompletedTask;
            }

            PacketWrites.Add(buffer.ToArray());
            var failure = FailNextWrite;
            FailNextWrite = WriteFailure.None;
            if (failure == WriteFailure.Io) return ValueTask.FromException(new IOException("Synthetic encrypted write failure."));
            if (failure == WriteFailure.Cancellation)
            {
                var source = CancelDuringWrite ?? throw new InvalidOperationException("Cancellation injection requires a live token source.");
                Require(source.Token != cancellationToken, "A retired producer still owns the writer's cancellation token.");
                source.Cancel();
                // Inject a writer failure independently of the producer's token.
                // A producer cancel alone cannot cancel an accepted wire frame.
                return ValueTask.FromException(new OperationCanceledException("Synthetic encrypted writer cancellation.", cancellationToken));
            }
            return ValueTask.CompletedTask;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            ReadCalls++;
            ObjectDisposedException.ThrowIf(IsDisposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            // Fragment the actual RSA response to exercise ReadExactlyAsync rather than assuming one read.
            return incoming.ReadAsync(buffer[..Math.Min(buffer.Length, 17)], cancellationToken);
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            ReadCalls++;
            ObjectDisposedException.ThrowIf(IsDisposed, this);
            return incoming.Read(buffer, offset, count);
        }

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            if (disposing) incoming.Dispose();
            base.Dispose(disposing);
        }
    }

    private static async Task ExpectAsync<T>(Func<Task> operation) where T : Exception
    {
        try { await operation(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
