using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Impact.Server.Protocol;

public sealed class GameConnection(Stream stream, ConnectionOutputOptions? outputOptions = null) : IGameConnection
{
    private Rc4? receiveCipher;
    private Rc4? sendCipher;
    private ConnectionOutputQueue? output;
    private ConnectionInputQueue? input;
    private readonly object receiveGate = new();
    private bool directReceiving;
    private Task? disposal;
    private int disposing;
    private int closed;
    private int handshakeStarted;
    public const int MaximumPayload = ushort.MaxValue;
    public bool IsClosed => Volatile.Read(ref closed) != 0;
    public Guid Generation { get; } = Guid.NewGuid();
    public ConnectionOutputSnapshot? OutputSnapshot => output?.Snapshot;
    public ConnectionInputSnapshot? InputSnapshot => input?.Snapshot;

    public async Task HandshakeAsync(CancellationToken cancellationToken)
    {
        RequireOpen();
        if (Interlocked.Exchange(ref handshakeStarted, 1) != 0)
            throw new InvalidOperationException("The game transport handshake can only run once.");
        var policy = outputOptions ?? new ConnectionOutputOptions();
        policy.Validate();
        // Client 0x141380560: two LE lengths, then unsigned big-endian N and E.
        using var rsa = RSA.Create(2048);
        var parameters = rsa.ExportParameters(false);
        var modulus = parameters.Modulus!;
        var exponent = parameters.Exponent!;
        var hello = new byte[8 + modulus.Length + exponent.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(hello, (uint)modulus.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(hello.AsSpan(4), (uint)exponent.Length);
        modulus.CopyTo(hello, 8);
        exponent.CopyTo(hello, 8 + modulus.Length);
        await stream.WriteAsync(hello, cancellationToken);
        var encryptedKey = new byte[modulus.Length];
        await stream.ReadExactlyAsync(encryptedKey, cancellationToken);
        var key = rsa.Decrypt(encryptedKey, RSAEncryptionPadding.Pkcs1);
        try
        {
            if (key.Length != 5)
                throw new InvalidDataException("Expected the client's five-byte session key.");
            receiveCipher = new Rc4(key);
            sendCipher = new Rc4(key);
            output = new ConnectionOutputQueue(policy, WriteFrameAsync, AbortTransport);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    public void EnableReceiveQueue(ConnectionInputOptions? inputOptions = null)
    {
        lock (receiveGate)
        {
            RequireOutput();
            if (input is not null) throw new InvalidOperationException("The game receive queue is already enabled.");
            if (directReceiving) throw new InvalidOperationException("Cannot replace an active game frame reader.");
            input = new(inputOptions ?? new(), ReadTransportAsync, AbortTransport);
        }
    }

    public Task<byte[]?> ReceiveAsync(CancellationToken cancellationToken)
    {
        lock (receiveGate)
        {
            RequireOpen();
            if (Volatile.Read(ref disposing) != 0) throw new IOException("The game connection is draining.");
            if (input is not null) return input.ReceiveAsync(cancellationToken);
            if (directReceiving) throw new InvalidOperationException("Only one reader can receive game frames.");
            directReceiving = true;
        }
        return ReceiveDirectAsync(cancellationToken);
    }

    private async Task<byte[]?> ReceiveDirectAsync(CancellationToken cancellationToken)
    {
        try { return await ReadTransportAsync(null, cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException error)
        {
            // Legacy direct reads cannot resume after cancellation of a partial
            // wire frame. Production queued consumer cancellation never gets here.
            AbortTransport(error);
            throw;
        }
        finally { lock (receiveGate) directReceiving = false; }
    }

    private async Task<byte[]?> ReadTransportAsync(Action<int>? reservePayload, CancellationToken cancellationToken)
    {
        RequireOpen();
        var cipher = receiveCipher ?? throw new InvalidOperationException("Handshake required.");
        try
        {
            var header = new byte[2];
            var first = await stream.ReadAsync(header.AsMemory(0, 1), cancellationToken).AsTask()
                .WaitAsync(cancellationToken).ConfigureAwait(false);
            if (first == 0)
                return null;
            await stream.ReadExactlyAsync(header.AsMemory(1), cancellationToken).AsTask()
                .WaitAsync(cancellationToken).ConfigureAwait(false);
            var length = BinaryPrimitives.ReadUInt16LittleEndian(header);
            if (length < 2)
                throw new InvalidDataException("Payload must contain a two-byte message identifier.");
            reservePayload?.Invoke(length);
            var payload = new byte[length];
            await stream.ReadExactlyAsync(payload, cancellationToken).AsTask()
                .WaitAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            cipher.Transform(payload);
            return payload;
        }
        catch (ObjectDisposedException error) when (IsClosed)
        {
            throw new IOException("The game transport has closed.", error);
        }
    }

    // Completion means the owned immutable frame was admitted to this socket's
    // reliable FIFO, not that the peer received it. Business gates never wait on
    // the socket; initialization/lifecycle can explicitly drain an accepted prefix.
    public Task SendAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        if (payload.Length is < 2 or > MaximumPayload)
            throw new ArgumentOutOfRangeException(nameof(payload));
        RequireOutput().EnqueueReliable(payload, cancellationToken);
        return Task.CompletedTask;
    }

    // Admit the entire protocol group before a publisher advances its baseline.
    // The unique writer preserves both intra-group and inter-group FIFO ordering.
    public Task SendBatchAsync(IReadOnlyList<byte[]> frames, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frames);
        RequireOutput().EnqueueReliable(frames, cancellationToken);
        return Task.CompletedTask;
    }

    public Task FlushAsync(CancellationToken cancellationToken = default)
        => RequireOutput().FlushAsync(cancellationToken);

    // Gateway closes input admission before final backend retirement while its
    // one reliable writer remains available for already accepted final replies.
    public Task StopReceivingAsync() => input?.DisposeAsync().AsTask() ?? Task.CompletedTask;

    // A lossy producer can cancel while waiting and reject a stale frame BEFORE
    // advancing RC4. Once writing starts, retirement of its producer cannot
    // cancel a partial frame and close a still-needed World connection.
    // The predicate must be an in-memory read, with no business/scene gate or I/O.
    public Task<bool> TrySendAsync(ReadOnlyMemory<byte> payload, Func<bool> eligible, CancellationToken cancellationToken)
    {
        if (payload.Length is < 2 or > MaximumPayload)
            throw new ArgumentOutOfRangeException(nameof(payload));
        return RequireOutput().EnqueueLossy(payload, eligible, cancellationToken);
    }

    private async Task WriteFrameAsync(ReadOnlyMemory<byte> payload, CancellationToken writeToken)
    {
        RequireOpen();
        var cipher = sendCipher ?? throw new InvalidOperationException("Handshake required.");
        var frame = new byte[payload.Length + 2];
        BinaryPrimitives.WriteUInt16LittleEndian(frame, (ushort)payload.Length);
        payload.CopyTo(frame.AsMemory(2));
        cipher.Transform(frame.AsSpan(2));
        // Only the connection writer can advance this cipher. Timeout/partial
        // write closes this stream; the next operation must never reuse RC4.
        await stream.WriteAsync(frame, writeToken).ConfigureAwait(false);
    }

    public ValueTask DisposeAsync()
    {
        lock (receiveGate)
        {
            Interlocked.Exchange(ref disposing, 1);
            disposal ??= DisposeCoreAsync();
            return new(disposal);
        }
    }

    private async Task DisposeCoreAsync()
    {
        // Stop the unique receive pump without treating normal exit as an output
        // fault. Its consumer cannot restart a half-read packet during teardown.
        if (input is not null) await input.DisposeAsync().ConfigureAwait(false);
        // Normal exit gives already accepted reliable frames bounded drain time.
        // A failed transport has already aborted its writer and cannot be resumed.
        if (output is not null) await output.DisposeAsync().ConfigureAwait(false);
        Interlocked.Exchange(ref closed, 1);
        await stream.DisposeAsync();
    }

    public void Abort(Exception? reason = null)
    {
        var error = reason ?? new IOException("The game connection was aborted.");
        AbortTransport(error);
    }

    private void AbortTransport(Exception error)
    {
        if (Interlocked.Exchange(ref closed, 1) != 0) return;
        input?.Abort(error);
        output?.Abort(error);
        stream.Dispose();
    }

    private ConnectionOutputQueue RequireOutput()
    {
        RequireOpen();
        if (Volatile.Read(ref disposing) != 0) throw new IOException("The game connection is draining.");
        return output ?? throw new InvalidOperationException("Handshake required.");
    }

    private void RequireOpen()
    {
        if (IsClosed) throw new IOException("The game transport has closed.");
    }
}
