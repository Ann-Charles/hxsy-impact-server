using System.Buffers.Binary;
using System.Diagnostics;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed partial class Role
    {
        internal async Task<object> ApplyNativeAdventureRoad(uint[] before, uint[] expected, bool reset,
            Func<object, Task>? observe = null)
        {
            var steps = new List<object>();
            var wire = new List<object>();
            var journal = new List<object>();
            var current = before;
            if (reset)
            {
                current = await Send(new PacketWriter(AdventureRoadPackets.ResetRequest).Build(), [40]);
                steps.Add(new { Operation = "native-reset", Current = current });
            }
            var added = expected.Except(current).ToArray();
            if (added.Length != 0)
            {
                var request = new PacketWriter(AdventureRoadPackets.LearnRequest).U16(checked((ushort)added.Length));
                foreach (var position in added) request.U32(position);
                current = await Send(request.Build(), expected);
                steps.Add(new { Operation = "native-learn", Requested = added, Current = current });
            }
            Require(current.Order().SequenceEqual(expected.Order()), "Native Road operation did not produce the exact expected node set.");
            return new { Before = before, Expected = expected, Actual = current, Steps = steps, NativeWire = wire,
                Boundary = "Native committed node selection and later retained state do not alone prove every passive combat consequence." };

            async Task<uint[]> Send(byte[] request, uint[] required)
            {
                using var observed = zone!.Observe(p => Id(p) == 52112, 4);
                var sentAt = Stopwatch.GetTimestamp(); var sentUtc = DateTimeOffset.UtcNow;
                var requestHex = Convert.ToHexString(request);
                await Record(new { Phase = "request-attempt", At = sentAt, Utc = sentUtc, RequestHex = requestHex });
                await zone.Send(request);
                await Record(new { Phase = "request-send-completed", At = Stopwatch.GetTimestamp(), Utc = DateTimeOffset.UtcNow,
                    RequestHex = requestHex, OriginalRequestAt = sentAt });
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                var frame = (await observed.ReadAsync(deadline.Token)).Payload;
                var exchange = new { RequestSentTimestamp = sentAt, RequestSentUtc = sentUtc,
                    ResponseTimestamp = Stopwatch.GetTimestamp(), ResponseUtc = DateTimeOffset.UtcNow,
                    RequestHex = requestHex, ResponseHex = Convert.ToHexString(frame) };
                wire.Add(exchange);
                await Record(new { Phase = "response-read", Exchange = exchange });
                Require(frame.Length >= 8, "Native Road state was truncated.");
                var count = BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(6));
                Require(frame.Length == 8 + count * 4, "Native Road state length differs from its native count.");
                var actual = Enumerable.Range(0, count).Select(i => BinaryPrimitives.ReadUInt32LittleEndian(frame.AsSpan(8 + i * 4))).ToArray();
                Require(actual.Order().SequenceEqual(required.Order()), "Native Road request rejected or returned another committed node set.");
                return actual;
            }

            async Task Record(object entry)
            {
                journal.Add(entry);
                if (observe is not null)
                    await observe(new { Before = before, Expected = expected, Reset = reset, Events = journal.ToArray(),
                        Boundary = "Actual native Road request attempts, completed sends and original state response bytes, journaled before parsing. A send is not a commit, and parsed nodes do not replace raw/Confirmed evidence." });
            }
        }
    }
}
