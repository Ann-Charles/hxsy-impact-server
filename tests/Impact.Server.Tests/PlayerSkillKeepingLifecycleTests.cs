using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static class PlayerSkillKeepingLifecycleTests
{
    public static void Run()
    {
        foreach (var exit in new[] { "deadline", "release", "targets", "fault", "movement" }) Verify(exit);
        VerifyCooldownPackets();
    }

    private static void Verify(string exit)
    {
        var clock = new Clock();
        var world = new SharedSceneInstance(new("bounded-keeping-lifecycle-fixture"),
            [new(1, 1, new(4, 0), IsOffensiveTarget: true, InitialMaxHp: exit == "targets" ? 1u : 10000u,
                InitialLevel: 1, BodyRadius: .5f)], clock, combatRandom: new FixedRandom());
        Require(PlayerOffensiveCacheSnapshot.TryCreate(CharacterInitialProfile.Create(4), out var cache), "Cache missing.");
        var player = world.RegisterPlayer(1, 1, new(0, 0), 351, 351, offensiveCache: cache);
        var targetActor = world.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Biology);
        Require(world.TryGetBiologyCombatTarget(player, targetActor.ActorId, out var target), "Target missing.");
        var runtime = world.CreateOrdinarySpellEffectRuntime(_ => new(null, "No roots in damage/lifetime fixture"), new FixedRandom());
        Require(world.TryEnsureCombatEffectOwners(runtime,
            [new(player.ActorId, player.Token), new(target!.Actor.ActorId, target.Incarnation)]), "Owners missing.");
        var attributes = new CandidatePlayerMeleeTarget(1, 1, 0, 0);
        var definition = new CurrentTargetedSkillDefinition(60010, 4, 2190, 60010, 30, 0, 10, 0, 0, 1,
            new(100, 0, 0, 0, 0, 0, 0, 0, 0), "synthetic-spell", "synthetic-formula", [])
            { Presentation = new(0, 0, 1), DefinitionFlags = 0x1000000000UL };
        var profile = new ScenePlayerTargetSkillProfile(definition, new(1, 1, 100, 0, 100, 0, 0), cache!,
            [TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(400)], 30, 2, 10, "bounded keeping fixture")
        {
            EffectKeys = [false, false],
            AnimationDuration = TimeSpan.FromMilliseconds(600),
            KeepingInterval = TimeSpan.FromMilliseconds(600),
            KeepingMaximumDuration = TimeSpan.FromMilliseconds(1800),
            KeepingTargets = new(10, new Dictionary<uint, CandidatePlayerMeleeTarget> { [1] = attributes },
                state => state.IsComplete, "qualified live target fixture"),
            OrderedEffects = new(runtime, (context, _) => exit == "fault" ? null : new(context.Profile.Attacker, attributes,
                new(false, 0, 0, 0, short.MaxValue, 0, 0, 0, false, 0, 0, 0, "qualified staged fixture")),
                (_, _) => [], "ordered keeping fixture")
        };
        var costs = 0;
        ScenePlayerSkillResourceCommit Commit() { costs++; return new(true); }
        Require(world.TryBeginPlayerTargetSkill(player, target, attributes, profile, Commit, out var plan) is null,
            "Keeping admission failed.");
        clock.Advance(TimeSpan.FromMilliseconds(200));
        var first = world.DispatchPlayerTargetSkills();
        if (exit == "fault")
        {
            Require(first == 0 && world.ReadPlayerTargetSkillFaults().Single().Reason == "skill-ordered-damage-inputs-unavailable",
                "Ordered failure did not preserve its real diagnostic.");
        }
        else
        {
            Require(first == 1 && world.ReadPlayerTargetSkillFaults().Count == 0,
                "A complete bounded ordered cast failed first-impact validation.");
            if (exit == "release") Require(world.StopPlayerSkillKeeping(player), "Release not accepted.");
            if (exit == "movement") Require(world.MovePlayer(player, new(.1f, 0)), "Actual movement interruption was refused.");
            clock.Advance(TimeSpan.FromMilliseconds(200));
            world.DispatchPlayerTargetSkills();
            if (exit is "release" or "targets")
            {
                Require(!world.Snapshot().PlayerSkillEvents!.Any(e =>
                    e.Kind is SceneOrdinaryCombatEventKind.Completed or SceneOrdinaryCombatEventKind.Cancelled),
                    "Last hit prematurely retired the active keeping Motion tail.");
                clock.Advance(TimeSpan.FromMilliseconds(200)); world.DispatchPlayerTargetSkills();
            }
            if (exit == "deadline")
            {
                clock.Advance(TimeSpan.FromMilliseconds(400)); world.DispatchPlayerTargetSkills();
                Require(world.Snapshot().PlayerSkillEvents!.Any(e => e.Kind == SceneOrdinaryCombatEventKind.Started
                    && e.Plan.KeepingCycle == 1), "Keeping did not publish its second action cycle.");
                Require(costs == 1, "Continuation spent resources twice.");
                clock.Advance(TimeSpan.FromMilliseconds(1000)); world.DispatchPlayerTargetSkills();
                Require(world.ReadPlayerTargetSkillFaults().Count == 0, "Natural lifetime was logged as a cast fault.");
            }
        }
        var terminal = world.Snapshot().PlayerSkillEvents!.Where(e =>
            e.Kind is SceneOrdinaryCombatEventKind.Completed or SceneOrdinaryCombatEventKind.Cancelled).ToArray();
        var interrupted = exit is "fault" or "movement";
        Require(terminal.Length == 1 && terminal[0].Plan.CastId == plan!.CastId
            && terminal[0].Kind == (interrupted ? SceneOrdinaryCombatEventKind.Cancelled : SceneOrdinaryCombatEventKind.Completed),
            "Normal keeping completion and a real fault lost their distinct terminal outcomes.");
        var packet = TargetedSkillEventPackets.FromEvent(terminal[0]).Single();
        Require(packet.Length == 9 && BinaryPrimitives.ReadUInt16LittleEndian(packet) == SkillCastPackets.CancellationMessage
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == player.ActorId
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == definition.SkillId
            && packet[^1] == (interrupted ? 0 : 10), "Native end lost its actor/skill or used visible cancellation for normal completion.");
        world.DispatchPlayerTargetSkills();
        Require(world.Snapshot().PlayerSkillEvents!.Count(e => e.Kind is SceneOrdinaryCombatEventKind.Completed or SceneOrdinaryCombatEventKind.Cancelled) == 1,
            "Terminal clear repeated.");
        if (exit == "targets") return;
        Require(world.TryBeginPlayerTargetSkill(player, target, attributes, profile, Commit, out _) == ScenePlayerTargetSkillError.Cooldown,
            "Keeping completion bypassed its real cooldown.");
        clock.Advance(TimeSpan.FromSeconds(4));
        Require(world.TryBeginPlayerTargetSkill(player, target, attributes, profile, Commit, out _) is null && costs == 2,
            "Expired cooldown left the second cast blocked or spent twice.");
        Console.WriteLine($"Keeping lifecycle {exit}: passed");
    }

    private static void VerifyCooldownPackets()
    {
        var source = new ScenePlayerLease(1, Guid.NewGuid());
        var definition = new CurrentTargetedSkillDefinition(60010, 4, 2190, 60010, 30, 0, 10, 0, 0, 1,
            new(100, 0, 0, 0, 0, 0, 0, 0, 0), "fixture", "fixture", []) { Presentation = new(0, 0, 1) };
        Require(PlayerOffensiveCacheSnapshot.TryCreate(CharacterInitialProfile.Create(4), out var cache), "Cache missing.");
        var profile = new ScenePlayerTargetSkillProfile(definition, new(1, 1, 100, 0, 100, 0, 0), cache!,
            [TimeSpan.Zero], 30, 2, 10, "packet fixture") { KeepingInterval = TimeSpan.FromSeconds(1) };
        var plan = new ScenePlayerTargetSkillPlan(source, 2, Guid.NewGuid(), 1, 1, new(0, 0), profile, null, [0], TimeSpan.Zero);
        var item = new ScenePlayerTargetSkillEvent(1, TimeSpan.Zero, SceneOrdinaryCombatEventKind.Started, plan, -1, 0, null, null, null);
        var first = TargetedSkillEventPackets.FromEvent(item);
        Require(first.Count == 2 && BinaryPrimitives.ReadUInt16LittleEndian(first[1]) == SkillCastPackets.ActionMessage
            && BinaryPrimitives.ReadUInt32LittleEndian(first[1].AsSpan(12)) == 30 && first[1][^1] == 0,
            "First keeping action concealed its ordinary cooldown.");
        var next = TargetedSkillEventPackets.FromEvent(item with { Plan = plan with { KeepingCycle = 1 } });
        Require(next.Count == 1 && next[0][^1] == 1, "Continuation reset or cleared the running cooldown.");
        var zero = TargetedSkillEventPackets.FromEvent(item with { Plan = plan with { Profile = profile with { CooldownTenths = 0 } } });
        Require(zero.Count == 3 && zero[1][^1] == 1 && zero[2].SequenceEqual(SkillCooldownPackets.Update(definition.SkillId, 0)),
            "Zero-cooldown form keeping changed its established protocol.");
    }

    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    private sealed class FixedRandom : ICandidateOrdinaryMeleeRandom { public int Next(int bound) => 0; }
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(TimeSpan duration) => ticks += duration.Ticks;
    }
}
