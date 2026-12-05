using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static class ActiveAirEffectTests
{
    // Registered for concentrated testing; no live database or terrain-Z claim.
    public static Task Run()
    {
        var clock = new Clock();
        var world = new SharedSceneInstance(new("air-effects"), [], clock);
        var lease = world.RegisterPlayer(1, 1, new(10, 10), 10, 10, movementSpeed: 10);
        var owner = new CombatEffectEntity(lease.ActorId, lease.Token);
        var flight = Program(1, 0x20000, new CandidateEffectActiveFloatCommand(1, TimeSpan.FromSeconds(1.5), true));
        var fatigue = Program(2, 0x20000);
        var unrelated = Program(3, 0);
        var descent = Program(4, 0, new CandidateEffectFloatDownCommand(1));
        var programs = new[] { flight, fatigue, unrelated, descent }.ToDictionary(p => p.Definition.EffectId);
        var runtime = new CandidateCombatEffectRuntime(id => new(programs[id], null), (_, _, _) => null, _ => 0);
        Require(world.TryCommitCombatEffectState(runtime.PrepareOwnerRegistrations(
            [new(owner, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty)])), "Owner binding failed.");
        Require(world.RecordPlayerJumpMotion(lease, new(0, .88f, .88f, 4), true), "Jump baseline failed.");
        clock.Advance(TimeSpan.FromMilliseconds(200));
        var start = world.Snapshot().Elapsed;
        var height = CandidateActiveAirMotion.Begin(0, 0, .88f, 4, TimeSpan.Zero).HeightAt(start);
        Require(world.ReportPlayerAirHeight(lease, height), "Height report failed.");
        var proposal = runtime.PrepareBatch([new(1, owner, owner, 1, 1, 300), new(2, owner, owner, 1, 1, 600),
            new(3, owner, owner, 1, 1, 600)], start);
        Require(world.TryCommitCombatEffectState(proposal), "Glide graph did not commit.");
        var glide = world.Snapshot().WorldEffectEvents.Single(e => e.ActiveAirMotion is { Mode: 8 });
        var packet = WorldEffectPackets.FromEvent(glide, start);
        Require(BinaryPrimitives.ReadUInt16LittleEndian(packet) == 47983
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(18)) == 8
            && BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6))) > 0,
            "Glide packet lost its nonzero origin or mode8.");
        Require(world.MovePlayer(lease, new(11, 10)), "Active glide blocked ordinary movement as victim floating.");
        // No new C36684: descent consumes the retained active flight, and only
        // its flagged effects disappear in the same graph as the down command.
        Require(world.TryCommitCombatEffectState(runtime.PrepareBatch([new(4, owner, owner, 1, 1, 0)], start)),
            "Descent without another height report was rejected.");
        Require(runtime.Snapshot(owner).All(e => e.Definition.EffectId is not (1 or 2))
            && runtime.Snapshot(owner).Any(e => e.Definition.EffectId == 3), "Flight cleanup removed unrelated effects or retained fatigue.");
        var down = world.Snapshot().WorldEffectEvents.Last(e => e.AirMotion is { Mode: 6 });
        var descending = WorldEffectPackets.FromEvent(down, start);
        Require(BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32LittleEndian(descending.AsSpan(14))) < 0,
            "Descent did not activate the current negative-activation path.");
        clock.Advance(TimeSpan.FromSeconds(1));
        var retired = world.Snapshot(); var count = retired.LastWorldEffectSequence;
        Require(world.Snapshot().LastWorldEffectSequence == count, "Unchanged retirement replayed its physics reset.");
        Require(!world.ReportPlayerAirHeight(new(lease.ActorId, Guid.NewGuid()), 3), "Old lease changed current flight facts.");
        return Task.CompletedTask;
    }

    private static CandidateCombatEffectProgram Program(uint id, uint flags, params CandidateEffectOnceCommand[] once)
    {
        var definition = new CurrentCombatEffectDefinition(id, id.ToString(), 0, 1, flags, 0, 0, 0, 1,
            [], [], 0, 0, new('a', 64), new('b', 64), Enumerable.Repeat("", 63).ToArray());
        return new(definition, [], [], once, []);
    }
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(TimeSpan time) => ticks += time.Ticks;
    }
    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
}
