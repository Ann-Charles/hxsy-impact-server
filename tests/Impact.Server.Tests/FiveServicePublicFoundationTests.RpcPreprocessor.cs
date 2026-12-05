using System.Threading.Channels;
using Impact.Service.Transport;

internal static partial class FiveServicePublicFoundationTests
{
    private static async Task OrderedReceivePreprocessor()
    {
        Require(OrderedTransportPreprocessor<byte[], int>.CalculateWindow(8, 250, 100) == 2,
            "Receive concurrency ignored the actual full-frame reservation budget.");
        Expect<ArgumentOutOfRangeException>(() => OrderedTransportPreprocessor<byte[], int>.CalculateWindow(9, 1000, 100));
        Expect<ArgumentException>(() => new OrderedTransportPreprocessor<byte[], int>(2, 99, 100,
            _ => Task.FromResult(new byte[100]), (_, _) => 0));
        await OrderedPreparationAndBudget();
        await FailedPreparationRetainsPrefix();
        await SingleFrameDoesNotWaitForFill();
        await PreprocessorStopJoinsActualWork();
        await FailedCancellationStillJoinsActualWork();
        Console.WriteLine("Ordered receive preprocessing: completed later frames never overtake the held prefix, failed front poisons later publication, full-frame bytes/window remain bounded, first frame needs no fill, Stop joins every actual pure job even when a read cancellation callback throws.");
    }

    private static async Task OrderedPreparationAndBudget()
    {
        var input = Channel.CreateUnbounded<byte[]>();
        input.Writer.TryWrite(ReceiveTestFrame(1)); input.Writer.TryWrite(ReceiveTestFrame(2)); input.Writer.TryWrite(ReceiveTestFrame(3));
        var firstEntered = Signal(); var secondPrepared = Signal();
        using var releaseFirst = new ManualResetEventSlim();
        var reads = 0; var rawBytes = 0;
        var pipeline = new OrderedTransportPreprocessor<byte[], int>(4, 250, 100, async token =>
        {
            Interlocked.Increment(ref reads);
            var frame = await input.Reader.ReadAsync(token);
            Interlocked.Add(ref rawBytes, frame.Length); return frame;
        }, (frame, sequence) =>
        {
            Require(sequence == frame[0], "The reader changed a physical frame's original sequence.");
            if (frame[0] == 1) { firstEntered.TrySetResult(); releaseFirst.Wait(); }
            if (frame[0] == 2) secondPrepared.TrySetResult();
            return frame[0];
        });
        Task<OrderedTransportPreprocessor<byte[], int>.PreparedFrame>? head = null, follower = null;
        OrderedTransportPreprocessor<byte[], int>.PreparedFrame? first = null, second = null;
        try
        {
            head = pipeline.ReadAsync(); follower = pipeline.ReadAsync();
            await Task.WhenAll(firstEntered.Task, secondPrepared.Task).WaitAsync(Bound);
            Require(!head.IsCompleted && !follower.IsCompleted && pipeline.WindowSize == 2
                && pipeline.MaximumReservedBytes == 200 && pipeline.ReservedBytes == 200
                && Volatile.Read(ref reads) == 2 && Volatile.Read(ref rawBytes) == 200 && input.Reader.Count == 1,
                "A finished later frame escaped the ordered prefix or consumed raw input beyond the bounded window.");
            releaseFirst.Set(); first = await head.WaitAsync(Bound);
            Require(first.Sequence == 1 && first.Value == 1 && !follower.IsCompleted,
                "A later frame published while the first consumer still owned its delivered prefix.");
            first.Dispose(); first = null;
            second = await follower.WaitAsync(Bound);
            Require(second.Sequence == 2 && second.Value == 2 && pipeline.ReservedBytes <= pipeline.MaximumReservedBytes,
                "Released prefix did not deliver its exact next result within the original byte bound.");
        }
        finally
        {
            releaseFirst.Set(); first?.Dispose(); second?.Dispose();
            await pipeline.DisposeAsync().AsTask().WaitAsync(Bound);
            await RetirePreparedRead(head); await RetirePreparedRead(follower);
        }
        Require(pipeline.ReservedBytes == 0, "A retired ordered pipeline leaked retained frame reservations.");
    }

    private static async Task FailedPreparationRetainsPrefix()
    {
        var input = Channel.CreateUnbounded<byte[]>();
        input.Writer.TryWrite(ReceiveTestFrame(1)); input.Writer.TryWrite(ReceiveTestFrame(2));
        using var releaseFailure = new ManualResetEventSlim();
        var firstEntered = Signal(); var laterPrepared = Signal();
        var pipeline = new OrderedTransportPreprocessor<byte[], int>(2, 200, 100,
            token => input.Reader.ReadAsync(token).AsTask(), (frame, _) =>
            {
                if (frame[0] == 1)
                {
                    firstEntered.TrySetResult(); releaseFailure.Wait();
                    throw new InvalidDataException("Controlled original first-frame verification failure.");
                }
                laterPrepared.TrySetResult(); return frame[0];
            });
        Task<OrderedTransportPreprocessor<byte[], int>.PreparedFrame>? head = null, follower = null;
        try
        {
            head = pipeline.ReadAsync(); follower = pipeline.ReadAsync();
            await Task.WhenAll(firstEntered.Task, laterPrepared.Task).WaitAsync(Bound);
            Require(!head.IsCompleted && !follower.IsCompleted, "A future prepared frame published before the front's actual verification.");
            releaseFailure.Set();
            var failure = await ExpectAsync<InvalidDataException>(() => head!);
            Require(failure.Message == "Controlled original first-frame verification failure.", "The original bad-front evidence changed.");
            await RequireUnpublishedPreparedRead(follower!);
            var replay = await ExpectAsync<InvalidDataException>(() => pipeline.ReadAsync());
            Require(replay.Message == failure.Message, "Retrying receive bypassed the failed physical prefix and exposed a later body.");
        }
        finally
        {
            releaseFailure.Set(); await pipeline.DisposeAsync().AsTask().WaitAsync(Bound);
            await RetirePreparedRead(head); await RetirePreparedRead(follower);
        }
    }

    private static async Task SingleFrameDoesNotWaitForFill()
    {
        var input = Channel.CreateUnbounded<byte[]>(); input.Writer.TryWrite(ReceiveTestFrame(1));
        var pipeline = new OrderedTransportPreprocessor<byte[], int>(4, 400, 100,
            token => input.Reader.ReadAsync(token).AsTask(), (frame, _) => frame[0]);
        try
        {
            using var first = await pipeline.ReadAsync().WaitAsync(Bound);
            Require(first.Sequence == 1 && first.Value == 1 && pipeline.WindowSize == 4,
                "One available frame waited for an otherwise empty receive window to fill.");
        }
        finally { await pipeline.DisposeAsync().AsTask().WaitAsync(Bound); }
    }

    private static async Task PreprocessorStopJoinsActualWork()
    {
        var input = Channel.CreateUnbounded<byte[]>(); input.Writer.TryWrite(ReceiveTestFrame(1));
        var entered = Signal(); var secondRead = Signal(); var readCancelled = Signal();
        using var release = new ManualResetEventSlim(); var reads = 0;
        var pipeline = new OrderedTransportPreprocessor<byte[], int>(2, 200, 100, async token =>
        {
            if (Interlocked.Increment(ref reads) == 2) secondRead.TrySetResult();
            try { return await input.Reader.ReadAsync(token); }
            catch (OperationCanceledException) { readCancelled.TrySetResult(); throw; }
        }, (frame, _) => { entered.TrySetResult(); release.Wait(); return frame[0]; });
        Task<OrderedTransportPreprocessor<byte[], int>.PreparedFrame>? head = null; Task? stopping = null;
        try
        {
            head = pipeline.ReadAsync(); await Task.WhenAll(entered.Task, secondRead.Task).WaitAsync(Bound);
            stopping = pipeline.DisposeAsync().AsTask(); await readCancelled.Task.WaitAsync(Bound);
            await Eventually(() => pipeline.ReservedBytes == 100);
            Require(!stopping.IsCompleted,
                "Stop pretended an uncancelled pure preparation had retired or released its retained body.");
            release.Set(); await stopping.WaitAsync(Bound);
            await RequireUnpublishedPreparedRead(head!);
            Require(pipeline.ReservedBytes == 0, "Actual joined Stop did not release its full-frame reservations.");
        }
        finally
        {
            release.Set(); await (stopping ?? pipeline.DisposeAsync().AsTask()).WaitAsync(Bound);
            await RetirePreparedRead(head);
        }
    }

    private static async Task FailedCancellationStillJoinsActualWork()
    {
        var input = Channel.CreateUnbounded<byte[]>();
        input.Writer.TryWrite(ReceiveTestFrame(1)); input.Writer.TryWrite(ReceiveTestFrame(2));
        var firstEntered = Signal(); var secondEntered = Signal(); var firstFinished = Signal();
        var registered = Signal(); var callbackEntered = Signal(); var readCancelled = Signal();
        using var releaseFirst = new ManualResetEventSlim();
        using var releaseSecond = new ManualResetEventSlim();
        var callbackFailure = new InvalidOperationException("Controlled read cancellation callback failure.");
        CancellationTokenRegistration badRegistration = default;
        var reads = 0;
        var pipeline = new OrderedTransportPreprocessor<byte[], int>(3, 300, 100, async token =>
        {
            if (Interlocked.Increment(ref reads) == 3)
            {
                // Retain this registration until disposal has really finished:
                // unwinding the cancelled read must not unregister the failure.
                badRegistration = token.Register(() =>
                { callbackEntered.TrySetResult(); throw callbackFailure; });
                registered.TrySetResult();
            }
            try { return await input.Reader.ReadAsync(token); }
            catch (OperationCanceledException) { readCancelled.TrySetResult(); throw; }
        }, (frame, _) =>
        {
            if (frame[0] == 1)
            {
                firstEntered.TrySetResult(); releaseFirst.Wait(); firstFinished.TrySetResult();
            }
            else { secondEntered.TrySetResult(); releaseSecond.Wait(); }
            return frame[0];
        });
        Task<OrderedTransportPreprocessor<byte[], int>.PreparedFrame>? head = null;
        Task? stopping = null;
        Exception? stopFailure = null;
        try
        {
            head = pipeline.ReadAsync();
            await Task.WhenAll(firstEntered.Task, secondEntered.Task, registered.Task).WaitAsync(Bound);
            stopping = pipeline.DisposeAsync().AsTask();
            await Task.WhenAll(callbackEntered.Task, readCancelled.Task).WaitAsync(Bound);
            await Eventually(() => pipeline.ReservedBytes == 200);
            // Let the cancellation failure settle while both real preparations
            // remain held; a faulted CancelAsync must not complete disposal.
            await Task.WhenAny(stopping, Task.Delay(TimeSpan.FromMilliseconds(30)));
            Require(!stopping.IsCompleted && pipeline.ReservedBytes == 200,
                "A throwing read cancellation callback completed Stop or cleared bodies before the actual pure jobs joined.");

            releaseFirst.Set(); await firstFinished.Task.WaitAsync(Bound);
            await RequireUnpublishedPreparedRead(head);
            Require(!stopping.IsCompleted && pipeline.ReservedBytes == 100,
                "Stop joined only the observed front and released a still-running buffered pure job.");

            releaseSecond.Set();
            try { await stopping.WaitAsync(Bound); }
            catch (Exception error) { stopFailure = error; }
            Require(stopFailure is AggregateException aggregate
                && aggregate.Flatten().InnerExceptions.Any(error => ReferenceEquals(error, callbackFailure)),
                "Actual joined Stop lost or replaced the original cancellation callback failure.");
            Require(pipeline.ReservedBytes == 0,
                "Joined Stop with a failed cancellation callback leaked its full-frame reservations.");
            await RequireUnpublishedPreparedRead(pipeline.ReadAsync());
        }
        finally
        {
            releaseFirst.Set(); releaseSecond.Set();
            try { await (stopping ?? pipeline.DisposeAsync().AsTask()).WaitAsync(Bound); }
            catch (AggregateException error) when (error.Flatten().InnerExceptions.Any(inner => ReferenceEquals(inner, callbackFailure))) { }
            await RetirePreparedRead(head);
            badRegistration.Dispose();
        }
    }

    private static byte[] ReceiveTestFrame(byte id)
    { var value = new byte[100]; value[0] = id; return value; }
    private static async Task RequireUnpublishedPreparedRead(Task<OrderedTransportPreprocessor<byte[], int>.PreparedFrame> read)
    {
        try { using var unexpected = await read.WaitAsync(Bound); }
        catch (Exception error) when (error is OperationCanceledException or ObjectDisposedException or InvalidDataException) { return; }
        throw new InvalidOperationException("A stopped/failed ordered prefix still delivered a later prepared body.");
    }
    private static async Task RetirePreparedRead(Task<OrderedTransportPreprocessor<byte[], int>.PreparedFrame>? read)
    {
        if (read is null) return;
        try { using var value = await read.WaitAsync(Bound); }
        catch (Exception error) when (error is OperationCanceledException or ObjectDisposedException or InvalidDataException) { }
    }
}
