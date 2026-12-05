using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Protocol;

internal static class DerivedStatePublisherTests
{
    internal static async Task Run()
    {
        var profile = CharacterInitialProfile.Create(4);
        using var stream = new GameConnectionFailureTests.FaultingDuplexStream();
        await using var connection = new GameConnection(stream);
        await connection.HandshakeAsync(CancellationToken.None);
        // Distinct domain objects with the same wire values arise from scene and
        // session producers. Reference equality is not a publication watermark.
        await Task.WhenAll(
            PlayerDerivedStatsPublisher.PublishAsync(connection, 1, profile, CancellationToken.None),
            PlayerDerivedStatsPublisher.PublishAsync(connection, 1, profile with { CurrentHp = 100 }, CancellationToken.None));
        await connection.FlushAsync();
        Require(stream.PacketWrites.Count == 1, "Concurrent producers published the same derived state twice.");
        var changed = profile with { DerivedField72 = profile.DerivedField72 + 10 };
        await PlayerDerivedStatsPublisher.PublishAsync(connection, 1, changed, CancellationToken.None);
        await connection.FlushAsync();
        var cipher = new Rc4([1, 2, 3, 4, 5]);
        foreach (var (frame, expected) in stream.PacketWrites.Zip(new[] { profile, changed }))
        {
            var payload = frame[2..]; cipher.Transform(payload);
            Require(BinaryPrimitives.ReadUInt16LittleEndian(payload) == 8825
                && payload.SequenceEqual(InitialStatsPackets.DerivedStats(expected)), "A changed derived snapshot was suppressed or altered.");
        }
        Require(stream.PacketWrites.Count == 2, "Changing an actual derived value did not publish a new snapshot.");

        // A rate-only change must not be suppressed by identical S8825 bytes.
        var rateChanged = changed with { DerivedAttributePercentages = new(1, 0, 0, 0, 0, 0) };
        await PlayerDerivedStatsPublisher.PublishAsync(connection, 1, rateChanged, CancellationToken.None);
        await connection.FlushAsync();
        Require(stream.PacketWrites.Count == 9, "Rate-only changes did not publish a complete stats/rates batch.");
        for (var index = 0; index < 7; index++)
        {
            var payload = stream.PacketWrites[index + 2][2..]; cipher.Transform(payload);
            if (index == 0)
                Require(payload.SequenceEqual(InitialStatsPackets.DerivedStats(changed)), "Rate publication changed the base stats.");
            else
            {
                var reader = new PacketReader(payload);
                Require(reader.U16() == 57191 && reader.U32() == 1 && reader.U16() == 1336 + index
                    && reader.U32() == BitConverter.SingleToUInt32Bits(index == 1 ? 1f : 0f) && reader.Byte() == 0,
                    "The common exit did not publish exact basic attribute rate values.");
                reader.End();
            }
        }
        // Admission is not physical sending: the writer's failure is surfaced by
        // the explicit prefix drain, without retrying the batch on the old cipher.
        stream.FailNextWrite = GameConnectionFailureTests.WriteFailure.Io;
        try
        {
            await PlayerDerivedStatsPublisher.PublishAsync(connection, 1,
                changed with { DerivedAttributePercentages = new(2, 0, 0, 0, 0, 0) }, CancellationToken.None);
            await connection.FlushAsync();
            throw new InvalidOperationException("Failed derived publication was swallowed.");
        }
        catch (IOException) { }
        Require(stream.PacketWrites.Count == 10 && connection.IsClosed, "A failed derived batch retried or continued.");
        try
        {
            await PlayerDerivedStatsPublisher.PublishAsync(connection, 1, rateChanged, CancellationToken.None);
            throw new InvalidOperationException("A cached snapshot falsely succeeded on the closed connection.");
        }
        catch (IOException) { }

        using var reentry = new GameConnectionFailureTests.FaultingDuplexStream();
        await using var reconnected = new GameConnection(reentry);
        await reconnected.HandshakeAsync(CancellationToken.None);
        await PlayerDerivedStatsPublisher.PublishAsync(reconnected, 1, changed, CancellationToken.None);
        await reconnected.FlushAsync();
        Require(reentry.PacketWrites.Count == 1, "Reconnection inherited the old connection's publication watermark.");
        await PlayerDerivedStatsPublisher.PublishAsync(reconnected, 1, changed, CancellationToken.None, force: true);
        await reconnected.FlushAsync();
        Require(reentry.PacketWrites.Count == 2, "Explicit journal-gap reconstruction was suppressed by deduplication.");
        await PlayerDerivedStatsPublisher.PublishAsync(reconnected, 1, changed, CancellationToken.None);
        await reconnected.FlushAsync();
        Require(reentry.PacketWrites.Count == 2, "Journal recovery made subsequent ordinary snapshots replay.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
