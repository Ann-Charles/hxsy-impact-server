using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Threading.Channels;
using Impact.Server.Protocol;

internal static class ConnectionPipelineTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(3);
    private static readonly byte[] FirstPayload = [0x34, 0x12, 0x78, 0x56, 0x34, 0x12];
    private static readonly byte[] SecondPayload = [0x78, 0x56, 1, 2, 3, 4, 5, 6];

    internal static async Task Run()
    {
        await OutputAdmissionFifoAndCapturedPrefix();
        await LossyEligibilityAndProducerCancellation();
        await AtomicBudgetAndSlowConnectionIsolation();
        await FailedWriteCannotConfirmPrefix();
        await WireFifoAndIndependentCipher();
        await HalfFrameConsumerCancellationAndEof();
        await InputBudgetClosesOnlyItsConnection();
        await ShutdownStopsInputBeforeDrainingOutput();
    }

    private static async Task OutputAdmissionFifoAndCapturedPrefix()
    {
        var headEntered = Signal(); var releaseHead = Signal();
        var tailEntered = Signal(); var releaseTail = Signal();
        var written = new List<byte[]>();
        await using var queue = new ConnectionOutputQueue(new(MaximumQueueAgeMilliseconds: 30000), async (payload, token) =>
        {
            if (payload.Span[0] == 1) { headEntered.TrySetResult(); await releaseHead.Task.WaitAsync(token); }
            if (payload.Span[0] == 5) { tailEntered.TrySetResult(); await releaseTail.Task.WaitAsync(token); }
            written.Add(payload.ToArray());
        }, _ => { });
        try
        {
            queue.EnqueueReliable(new byte[] { 1, 0 }, default);
            await headEntered.Task.WaitAsync(Deadline);
            var owned = new byte[] { 2, 0, 7 };
            using var producer = new CancellationTokenSource();
            queue.EnqueueReliable([owned, new byte[] { 3, 0 }], producer.Token);
            queue.EnqueueReliable(new byte[] { 4, 0 }, default);
            owned[2] = 99;
            producer.Cancel();
            Require(queue.Snapshot is { AcceptedSequence: 3, CompletedSequence: 0, RetainedGroups: 2 }
                && queue.Snapshot.RetainedBytes > 0 && written.Count == 0,
                "Reliable admission waited for socket I/O or lost in-flight budget.");
            var prefix = queue.FlushAsync(default);
            Require(!prefix.IsCompleted, "Flush reported an uncompleted wire prefix as sent.");
            queue.EnqueueReliable(new byte[] { 5, 0 }, default);
            releaseHead.TrySetResult();
            await prefix.WaitAsync(Deadline);
            await tailEntered.Task.WaitAsync(Deadline);
            Require(queue.Snapshot.CompletedSequence == 3 && queue.Snapshot.AcceptedSequence == 4
                && written.Select(frame => frame[0]).SequenceEqual(new byte[] { 1, 2, 3, 4 })
                && written[1][2] == 7,
                "FIFO/batch order, owned payload, producer retirement or captured-prefix sealing failed.");
            releaseTail.TrySetResult();
            await queue.FlushAsync(default).WaitAsync(Deadline);
            Require(written.Select(frame => frame[0]).SequenceEqual(new byte[] { 1, 2, 3, 4, 5 }),
                "A later frame was lost or inserted into an earlier atomic batch.");
        }
        finally { releaseHead.TrySetResult(); releaseTail.TrySetResult(); }
    }

    private static async Task LossyEligibilityAndProducerCancellation()
    {
        var headEntered = Signal(); var releaseHead = Signal();
        var acceptedEntered = Signal(); var releaseAccepted = Signal();
        var written = new List<byte>();
        await using var queue = new ConnectionOutputQueue(new(MaximumQueueAgeMilliseconds: 30000), async (payload, token) =>
        {
            if (payload.Span[0] == 1) { headEntered.TrySetResult(); await releaseHead.Task.WaitAsync(token); }
            if (payload.Span[0] == 3) { acceptedEntered.TrySetResult(); await releaseAccepted.Task.WaitAsync(token); }
            written.Add(payload.Span[0]);
        }, _ => { });
        try
        {
            queue.EnqueueReliable(new byte[] { 1, 0 }, default);
            await headEntered.Task.WaitAsync(Deadline);
            var eligible = true;
            var skipped = queue.EnqueueLossy(new byte[] { 2, 0 }, () => eligible, default);
            Require(!skipped.IsCompleted, "Lossy enqueue falsely reported physical delivery.");
            eligible = false;
            releaseHead.TrySetResult();
            Require(!await skipped.WaitAsync(Deadline) && written.SequenceEqual(new byte[] { 1 }),
                "A retired lossy generation consumed a write before its eligibility check.");
            using var producer = new CancellationTokenSource();
            var accepted = queue.EnqueueLossy(new byte[] { 3, 0 }, () => true, producer.Token);
            await acceptedEntered.Task.WaitAsync(Deadline);
            producer.Cancel();
            Require(!accepted.IsCompleted && queue.Snapshot.Failure is null,
                "Retiring a producer canceled an already-started frame.");
            releaseAccepted.TrySetResult();
            Require(await accepted.WaitAsync(Deadline), "A completed eligible lossy write did not return actual success.");
            await queue.FlushAsync(default).WaitAsync(Deadline);
        }
        finally { releaseHead.TrySetResult(); releaseAccepted.TrySetResult(); }
    }

    private static async Task AtomicBudgetAndSlowConnectionIsolation()
    {
        var entered = Signal(); var release = Signal(); var aborted = Signal();
        var slowWrites = 0; var fastWrites = 0;
        await using var slow = new ConnectionOutputQueue(new(MaximumGroups: 2, MaximumBytes: 65537,
            MaximumQueueAgeMilliseconds: 30000), async (_, token) =>
        {
            Interlocked.Increment(ref slowWrites); entered.TrySetResult(); await release.Task.WaitAsync(token);
        }, _ => aborted.TrySetResult());
        await using var fast = new ConnectionOutputQueue(new(), (_, _) =>
        { Interlocked.Increment(ref fastWrites); return Task.CompletedTask; }, _ => { });
        try
        {
            slow.EnqueueReliable(new byte[40000], default);
            await entered.Task.WaitAsync(Deadline);
            fast.EnqueueReliable(new byte[] { 9, 0 }, default);
            await fast.FlushAsync(default).WaitAsync(Deadline);
            Require(fastWrites == 1 && slow.Snapshot.CompletedSequence == 0,
                "A slow connection held another connection's writer or prefix completion.");
            await Expect<IOException>(() =>
            {
                slow.EnqueueReliable([new byte[14000], new byte[14000]], default);
                return Task.CompletedTask;
            });
            await aborted.Task.WaitAsync(Deadline);
            Require(slow.Snapshot.AcceptedSequence == 1 && slowWrites == 1 && slow.Snapshot.Failure is not null
                && fast.Snapshot.Failure is null && fast.Snapshot.CompletedSequence == 1,
                "An oversized atomic batch was partially admitted or closed an unrelated connection.");
        }
        finally { release.TrySetResult(); }
    }

    private static async Task FailedWriteCannotConfirmPrefix()
    {
        var aborted = Signal();
        await using var queue = new ConnectionOutputQueue(new(), (_, _) =>
            Task.FromException(new IOException("Injected partial encrypted write.")), _ => aborted.TrySetResult());
        queue.EnqueueReliable(new byte[] { 1, 0 }, default);
        await aborted.Task.WaitAsync(Deadline);
        await Expect<IOException>(() => queue.FlushAsync(default));
        Require(queue.Snapshot.CompletedSequence == 0 && queue.Snapshot.AcceptedSequence == 1,
            "A failed partial write advanced the durable presentation prefix.");
    }

    private static async Task WireFifoAndIndependentCipher()
    {
        using var stream = new DuplexStream();
        await using var connection = new GameConnection(stream);
        await connection.HandshakeAsync(default);
        stream.PausePacketWrites();
        var first = FirstPayload.ToArray();
        var admission = connection.SendBatchAsync([first, SecondPayload], default);
        await stream.PacketWriteEntered.Task.WaitAsync(Deadline);
        Require(admission.IsCompletedSuccessfully && stream.PacketWrites.Count == 0,
            "Reliable wire admission waited for the stream or falsely recorded physical completion.");
        first[0] = 99;
        var flush = connection.FlushAsync();
        Require(!flush.IsCompleted, "Wire prefix drained while its encrypted frame remained paused.");
        stream.ReleasePacketWrites();
        await flush.WaitAsync(Deadline);
        Require(stream.PacketWrites.Count == 2
            && stream.PacketWrites[0].SequenceEqual(Convert.FromHexString("0600862B1B53C42F"))
            && stream.PacketWrites[1].SequenceEqual(Convert.FromHexString("0800B871CDC1514E0F17")),
            "RSA/RC4 FIFO differs from the independent known stream vector or source mutation changed an admitted frame.");
    }

    private static async Task HalfFrameConsumerCancellationAndEof()
    {
        using var stream = new DuplexStream();
        await using var connection = new GameConnection(stream);
        await connection.HandshakeAsync(default);
        var before = stream.ReadCalls;
        connection.EnableReceiveQueue();
        var peerCipher = new Rc4([1, 2, 3, 4, 5]);
        var first = WireFrame(FirstPayload, peerCipher);
        stream.Feed(first[..1]);
        await Until(() => stream.ReadCalls >= before + 2);
        using (var consumer = new CancellationTokenSource())
        {
            var waiting = connection.ReceiveAsync(consumer.Token);
            await Expect<InvalidOperationException>(async () => { _ = await connection.ReceiveAsync(default); });
            consumer.Cancel();
            await Expect<OperationCanceledException>(async () => { _ = await waiting; });
        }
        Require(!connection.IsClosed, "Consumer cancellation aborted the sole partial-header RC4 reader.");
        stream.Feed(first[1..5]);
        await Until(() => connection.InputSnapshot is { Reading: true, ReceivedSequence: 0 });
        using (var consumer = new CancellationTokenSource())
        {
            var waiting = connection.ReceiveAsync(consumer.Token);
            consumer.Cancel();
            await Expect<OperationCanceledException>(async () => { _ = await waiting; });
        }
        stream.Feed(first[5..]);
        Require((await connection.ReceiveAsync(default).WaitAsync(Deadline))!.SequenceEqual(FirstPayload),
            "Canceling a partial-payload consumer lost or re-read the retained frame.");
        var second = WireFrame(SecondPayload, peerCipher);
        foreach (var octet in second) stream.Feed([octet]);
        Require((await connection.ReceiveAsync(default).WaitAsync(Deadline))!.SequenceEqual(SecondPayload),
            "Fragmented input changed order or restarted the RC4 stream after cancellation.");
        stream.CompletePeer();
        Require(await connection.ReceiveAsync(default).WaitAsync(Deadline) is null
            && connection.InputSnapshot is { ReceivedSequence: 2, DeliveredSequence: 2, RetainedFrames: 0, EndOfStream: true },
            "EOF dropped a queued frame, retained an uncharged payload or failed to wake its consumer.");
    }

    private static async Task InputBudgetClosesOnlyItsConnection()
    {
        using var slowStream = new DuplexStream(); using var fastStream = new DuplexStream();
        await using var slow = new GameConnection(slowStream);
        await using var fast = new GameConnection(fastStream);
        await slow.HandshakeAsync(default); await fast.HandshakeAsync(default);
        slow.EnableReceiveQueue(new(MaximumFrames: 2)); fast.EnableReceiveQueue();
        var slowCipher = new Rc4([1, 2, 3, 4, 5]);
        slowStream.Feed(WireFrame(new byte[] { 1, 0 }, slowCipher));
        slowStream.Feed(WireFrame(new byte[] { 2, 0 }, slowCipher));
        slowStream.Feed(WireFrame(new byte[] { 3, 0 }, slowCipher));
        await Until(() => slow.IsClosed);
        Require(slow.InputSnapshot is { ReceivedSequence: 2, RetainedFrames: 0, Failure: not null }
            && !fast.IsClosed, "Input overflow replaced an older reliable frame or closed another connection.");
        await Expect<IOException>(async () => { _ = await slow.ReceiveAsync(default); });
        fastStream.Feed(WireFrame(FirstPayload, new Rc4([1, 2, 3, 4, 5])));
        Require((await fast.ReceiveAsync(default).WaitAsync(Deadline))!.SequenceEqual(FirstPayload),
            "An unrelated connection could not read after a peer's FIFO overflow.");
    }

    private static async Task ShutdownStopsInputBeforeDrainingOutput()
    {
        using var stream = new DuplexStream();
        await using var connection = new GameConnection(stream);
        await connection.HandshakeAsync(default);
        connection.EnableReceiveQueue();
        stream.Feed([6]); // The unique pump is waiting in a partial wire header.
        var waiting = connection.ReceiveAsync(default);
        stream.PausePacketWrites();
        await connection.SendAsync(FirstPayload, default);
        await stream.PacketWriteEntered.Task.WaitAsync(Deadline);
        var disposing = connection.DisposeAsync().AsTask();
        await Expect<IOException>(async () => { _ = await waiting; });
        Require(!disposing.IsCompleted && !stream.IsDisposed,
            "Shutdown closed the stream before draining an already accepted reliable frame.");
        await Expect<IOException>(() => connection.SendAsync(SecondPayload, default));
        stream.ReleasePacketWrites();
        await disposing.WaitAsync(Deadline);
        Require(stream.IsDisposed && connection.IsClosed && stream.PacketWrites.Count == 1
            && stream.PacketWrites[0].SequenceEqual(Convert.FromHexString("0600862B1B53C42F")),
            "Normal shutdown lost its accepted encrypted prefix or retained its reader/stream.");
    }

    private static byte[] WireFrame(byte[] payload, Rc4 peerCipher)
    {
        var frame = new byte[payload.Length + 2];
        BinaryPrimitives.WriteUInt16LittleEndian(frame, checked((ushort)payload.Length));
        payload.CopyTo(frame, 2);
        peerCipher.Transform(frame.AsSpan(2));
        return frame;
    }

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static async Task Until(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(Deadline);
        while (!condition()) await Task.Delay(1, timeout.Token);
    }
    private static async Task Expect<T>(Func<Task> operation) where T : Exception
    {
        try { await operation().WaitAsync(Deadline); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }

    // An actual RSA peer plus fragmented asynchronous reads; no preinstalled
    // cipher/reflection. Only packet writes can be paused after the handshake.
    private sealed class DuplexStream : Stream
    {
        private readonly Channel<byte[]> incoming = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions
        { SingleReader = true, SingleWriter = false, AllowSynchronousContinuations = false });
        private byte[]? current;
        private int offset;
        private int readCalls;
        private bool handshaken;
        private TaskCompletionSource? packetRelease;
        internal TaskCompletionSource PacketWriteEntered { get; } = Signal();
        internal List<byte[]> PacketWrites { get; } = [];
        internal int ReadCalls => Volatile.Read(ref readCalls);
        internal bool IsDisposed { get; private set; }
        internal void Feed(byte[] bytes)
        {
            if (!incoming.Writer.TryWrite(bytes.ToArray())) throw new IOException("Synthetic peer is closed.");
        }
        internal void CompletePeer() => incoming.Writer.TryComplete();
        internal void PausePacketWrites() => packetRelease = Signal();
        internal void ReleasePacketWrites() => packetRelease?.TrySetResult();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref readCalls);
            ObjectDisposedException.ThrowIf(IsDisposed, this);
            while (current is null || offset == current.Length)
            {
                if (!await incoming.Reader.WaitToReadAsync(cancellationToken)) return 0;
                if (!incoming.Reader.TryRead(out current)) continue;
                offset = 0;
            }
            var count = Math.Min(Math.Min(buffer.Length, current.Length - offset), 17);
            current.AsMemory(offset, count).CopyTo(buffer);
            offset += count;
            return count;
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(IsDisposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            if (!handshaken)
            {
                var modulusLength = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(buffer.Span));
                var exponentLength = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(buffer.Span[4..]));
                using var rsa = RSA.Create();
                rsa.ImportParameters(new RSAParameters
                {
                    Modulus = buffer.Slice(8, modulusLength).ToArray(),
                    Exponent = buffer.Slice(8 + modulusLength, exponentLength).ToArray()
                });
                Feed(rsa.Encrypt(new byte[] { 1, 2, 3, 4, 5 }, RSAEncryptionPadding.Pkcs1));
                handshaken = true;
                return;
            }
            if (packetRelease is { } release)
            {
                PacketWriteEntered.TrySetResult();
                await release.Task.WaitAsync(cancellationToken);
            }
            ObjectDisposedException.ThrowIf(IsDisposed, this);
            PacketWrites.Add(buffer.ToArray());
        }

        public override bool CanRead => !IsDisposed;
        public override bool CanWrite => !IsDisposed;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int start, int count) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int start, int count) => throw new NotSupportedException();
        public override void Flush() { }
        public override long Seek(long count, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            incoming.Writer.TryComplete();
            base.Dispose(disposing);
        }
    }
}
