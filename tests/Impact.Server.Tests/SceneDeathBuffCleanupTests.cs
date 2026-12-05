using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static class SceneDeathBuffCleanupTests
{
    public static Task Run()
    {
        foreach (var atCaster in new[] { true, false })
            foreach (var duration in new[] { 0, 1, 10 }) VerifyEndChildren(duration, atCaster);
        return Task.CompletedTask;
    }

    private static void VerifyEndChildren(int duration, bool atCaster)
    {
        var clock = new Clock();
        var world = new SharedSceneInstance(new("S002"), [Placement(1), Placement(2)], clock);
        world.UseScheduledSnapshots();
        var source = world.RegisterPlayer(1, 1, new(0, 0), 100, 100);
        var caster = new CombatEffectEntity(source.ActorId, source.Token);
        var biology = world.Snapshot().Actors.Where(a => a.Kind == SceneActorKind.Biology)
            .OrderBy(a => a.PlacementId).Select(a =>
            {
                Require(world.TryGetBiologyCombatTarget(source, a.ActorId, out var target), "Missing target incarnation.");
                return new CombatEffectEntity(a.ActorId, target!.Incarnation);
            }).ToArray();
        var victim = biology[0]; var unrelated = biology[1];
        var parent = Program(1) with
        {
            End = atCaster
                ? [new CandidateEffectChildCommand(1, [2], duration, 100, false, false, false) { AtCaster = true }]
                : [new CandidateEffectTargetChildCommand(1, 2, duration, 100, false, false)]
        };
        var programs = new[] { parent, Program(2), Program(3) }.ToDictionary(p => p.Definition.EffectId);
        var runtime = new CandidateCombatEffectRuntime(id => new(programs[id], null), (_, _, _) => null, _ => 0);
        Require(world.TryPrepareSpellParticipants(source, runtime, out var keys), "Ordinary runtime registration failed.");
        var initial = runtime.PrepareBatch([new(1, caster, victim, 1, 1, 1000), new(3, caster, unrelated, 1, 1, 1000)], TimeSpan.Zero);
        var bindings = CurrentOrdinaryEffectBuffBindings.Resolve(initial.Result,
            transition => keys![(transition.Change.After ?? transition.Change.Before).Caster], "Death cleanup clock reproduction");
        Require(world.TryCommitCombatEffectState(initial, bindings), "Initial Buff grant failed.");
        var retained = runtime.Snapshot(unrelated).Single();
        var deathAt = TimeSpan.FromSeconds(2);

        // Reproduce the old omitted-time call without mutating shared source
        // or committing its detached graph: End children use the last tick,
        // so notification preparation at the next frame must reject it.
        var stale = runtime.PrepareRemoval(victim, [1]);
        var child = stale.Result.Transitions.Single(t => t.Change.Before.Definition.EffectId == 2).Change.Before;
        Require(child.AppliedAt == TimeSpan.Zero && child.ExpiresAt < deathAt,
            "The old-call reproduction did not create a past-due child.");
        try
        {
            _ = CombatEffectBuffNotifications.Prepare(stale.Result, deathAt,
                CurrentOrdinaryEffectBuffBindings.Resolve(stale.Result,
                    transition => keys![(transition.Change.After ?? transition.Change.Before).Caster], "Old death cleanup call"));
            throw new InvalidOperationException("The strict past-due guard unexpectedly accepted the old death proposal.");
        }
        catch (ArgumentException error) when (error.Message.Contains("past-due finite addition", StringComparison.Ordinal)) { }

        clock.Advance(deathAt);
        Require(world.TryDamage(source, victim.ActorId, 100, 10).Accepted, "Biology death failed.");
        world.AdvanceScheduledFrame();
        var snapshot = world.Snapshot();
        Require(world.ReadCombatEffectFaults().Count == 0 && !runtime.ContainsOwner(victim),
            "Death cleanup faulted or retained the original Buff.");
        Require(runtime.Snapshot(unrelated).Single() == retained,
            "Death cleanup changed an unrelated living owner's Buff.");
        if (duration == 0 || !atCaster)
        {
            Require(runtime.Snapshot(caster).Count == 0 && snapshot.CombatBuffs!.Active.All(f => f.Instance.Definition.EffectId != 2),
                "Zero-duration or retired-recipient End child acquired a visible or lasting lifetime.");
        }
        else
        {
            var active = runtime.Snapshot(caster).Single();
            Require(active.Definition.EffectId == 2 && active.AppliedAt == deathAt
                && active.ExpiresAt == deathAt + TimeSpan.FromMilliseconds(duration * 100) && active.Stack == 1,
                "End child did not start once at the current scene death time.");
            var frame = snapshot.CombatBuffs!.Active.Single(f => f.Owner == caster);
            var reader = new PacketReader(frame.Render(deathAt, 1));
            Require(reader.U16() == BuffPackets.AddMessage && reader.U32() == caster.ActorId && reader.U32() == 2
                && reader.U32() == duration, "End child lost its full native finite duration.");
        }
        clock.Advance(TimeSpan.FromSeconds(2));
        world.AdvanceScheduledFrame();
        Require(runtime.Snapshot(caster).Count == 0 && world.ReadCombatEffectFaults().Count == 0
            && world.TryDamage(source, unrelated.ActorId, 1, 10).Accepted,
            "The next scene frame stopped, repeated the End grant or froze unrelated combat.");
        Console.WriteLine($"Death cleanup: atCaster={atCaster}; End duration={duration}; old call reproduces past-due rejection; current scene frame and next combat succeed.");
    }

    private static CandidateCombatEffectProgram Program(uint id)
        => new(new(id, id.ToString(), 0, 1, 0, 0, 0, 0, 5, [], [], 0, 0,
            new('a', 64), new('b', 64), Enumerable.Repeat("", 63).ToArray()), [], [], [], []);

    private static LocalScenePlacement Placement(uint id) => new(id, 47941, new(0, 0),
        IsOffensiveTarget: true, InitialMaxHp: 100, InitialLevel: 1, DeathCleanupProfile: new(false));

    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(TimeSpan duration) => ticks += duration.Ticks;
    }

    private static void Require(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }
}
