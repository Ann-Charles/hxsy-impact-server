using System.Buffers.Binary;
using Impact.Server.Hosting;
using Impact.Server.Protocol;

internal static class CurrencyStatePublisherTests
{
    internal static async Task Run()
    {
        using var stream = new GameConnectionFailureTests.FaultingDuplexStream();
        await using var connection = new GameConnection(stream);
        await connection.HandshakeAsync(CancellationToken.None);
        IReadOnlyDictionary<ushort, ulong> before = new Dictionary<ushort, ulong> { [1] = 17, [7] = 9, [14] = 33 };
        IReadOnlyDictionary<ushort, ulong> after = new Dictionary<ushort, ulong> { [1] = 17, [7] = 10, [2] = ulong.MaxValue };
        await CurrencyStatePublisher.PublishChangesAsync(connection, before, after, CancellationToken.None, [1]);
        await connection.FlushAsync();
        var cipher = new Rc4([1, 2, 3, 4, 5]);
        var balances = new List<KeyValuePair<ushort, ulong>>();
        foreach (var frame in stream.PacketWrites)
        {
            Require(BinaryPrimitives.ReadUInt16LittleEndian(frame) == 12, "Balance frame width changed.");
            var payload = frame[2..];
            cipher.Transform(payload);
            var reader = new PacketReader(payload);
            Require(reader.U16() == 30580, "A state exit changed the native currency message.");
            var key = reader.U16();
            var balance = reader.U32() | ((ulong)reader.U32() << 32);
            reader.End();
            balances.Add(new(key, balance));
        }
        Require(balances.SequenceEqual(new KeyValuePair<ushort, ulong>[] { new(1, 17), new(7, 10), new(2, ulong.MaxValue), new(14, 0) }),
            "Refresh ordering, high balance bits, changed keys or removed-key clearing differs.");
        await CurrencyStatePublisher.PublishChangesAsync(connection, after, after, CancellationToken.None);
        await connection.FlushAsync();
        Require(stream.PacketWrites.Count == 4, "An unchanged snapshot emitted duplicate balance packets.");

        try
        {
            await CurrencyStatePublisher.PublishAsync(connection, [new(7, 10), new(7, 20)], CancellationToken.None);
            throw new InvalidOperationException("A duplicate-key snapshot was accepted.");
        }
        catch (InvalidDataException) { }
        Require(stream.PacketWrites.Count == 4 && !connection.IsClosed,
            "Invalid producer data partially advanced transport before complete validation.");

        stream.FailNextWrite = GameConnectionFailureTests.WriteFailure.Io;
        try
        {
            await CurrencyStatePublisher.PublishAsync(connection, [new(7, 11), new(14, 2)], CancellationToken.None);
            await connection.FlushAsync();
            throw new InvalidOperationException("The encrypted write failure was swallowed.");
        }
        catch (IOException) { }
        Require(stream.PacketWrites.Count == 5 && connection.IsClosed,
            "Failed publication retried the write or continued the batch after transport closure.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
