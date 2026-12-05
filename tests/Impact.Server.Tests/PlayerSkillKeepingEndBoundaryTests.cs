using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Protocol;

// Pure in-memory clock boundaries only; creates no account, PG schema or
// persistent role and cannot count as retained native profession acceptance.
internal static class PlayerSkillKeepingEndBoundaryTests
{
    public static void Run()
    {
        ReleaseWaitsForEnd(stopAfterLastHit: false);
        ReleaseWaitsForEnd(stopAfterLastHit: true);
        ContinuationStartsAtEnd();
        TargetLossWaitsForEnd();
        DeadlineWaitsForEnd(200);
        DeadlineWaitsForEnd(500);
        InterruptTail(death: false);
        InterruptTail(death: true);
        InterruptTail(death: true, maximumMilliseconds: 200);
        OrdinarySkillRetainsItsLifecycle();
    }

    private static void ReleaseWaitsForEnd(bool stopAfterLastHit)
    {
        var state = new State();
        state.At(100);
        if (!stopAfterLastHit) Require(state.World.StopPlayerSkillKeeping(state.Player), "Real stop was refused.");
        state.At(300);
        Require(state.Terminals.Length == 0 && state.Hits == 2, "Last hit ended the clip early or repeated a hit.");
        if (stopAfterLastHit)
        {
            state.At(400);
            Require(state.World.StopPlayerSkillKeeping(state.Player), "Stop during the Motion tail was refused.");
        }
        state.At(799);
        Require(state.Terminals.Length == 0 && state.Starts == 1, "Stop advanced another cycle or cleared before Motion End.");
        state.At(800);
        state.RequireTerminal(SceneOrdinaryCombatEventKind.Completed, 10, 800);
        state.At(1400);
        Require(state.Terminals.Length == 1 && state.Starts == 1 && state.Hits == 2 && state.Costs == 1,
            "Completed tail replayed an action, hit, resource charge or terminal.");
    }

    private static void ContinuationStartsAtEnd()
    {
        var state = new State();
        state.At(100); state.At(300); state.At(799);
        Require(state.Starts == 1 && state.Terminals.Length == 0, "A future keeping cycle was published inside the previous tail.");
        state.At(800);
        Require(state.Starts == 2 && state.Terminals.Length == 0 && state.Costs == 1,
            "Motion boundary did not advance exactly one admitted cycle.");
        Require(state.World.StopPlayerSkillKeeping(state.Player), "Second-cycle stop failed.");
        state.At(900); state.At(1100); state.At(1599);
        Require(state.Hits == 4 && state.Terminals.Length == 0, "Second clip did not keep its own complete End.");
        state.At(1600);
        state.RequireTerminal(SceneOrdinaryCombatEventKind.Completed, 10, 1600);
    }

    private static void DeadlineWaitsForEnd(int deadlineMilliseconds)
    {
        var state = new State(deadlineMilliseconds);
        state.At(100); state.At(deadlineMilliseconds == 200 ? 200 : 300);
        state.At(deadlineMilliseconds);
        state.At(799);
        Require(state.Terminals.Length == 0 && state.Starts == 1,
            "Maximum duration cleared an active clip before End or re-armed a cycle.");
        Require(state.Hits == (deadlineMilliseconds == 200 ? 1 : 2), "The maximum duration emitted an extra cut.");
        state.At(800);
        state.RequireTerminal(SceneOrdinaryCombatEventKind.Completed, 10, 800);
    }

    private static void TargetLossWaitsForEnd()
    {
        var state = new State(extraTarget: true);
        state.At(50);
        Require(state.World.TryDamage(state.Player, state.OriginalTarget, 10000, 10).Change?.AfterHp == 0,
            "Actual in-memory primary death failed.");
        state.At(100); state.At(799);
        Require(state.Starts == 1 && state.Hits == 0 && state.Terminals.Length == 0,
            "Primary loss bypassed the active Motion End or hit the replacement early.");
        state.At(800);
        Require(state.Starts == 2 && state.Terminals.Length == 0,
            "A lawful replacement was not selected at the completed clip boundary.");
        Require(state.World.StopPlayerSkillKeeping(state.Player), "Replacement cycle stop failed.");
        state.At(900); state.At(1100); state.At(1599);
        Require(state.Hits == 2 && state.Terminals.Length == 0, "Replacement clip lost its real hit/End gates.");
        state.At(1600);
        state.RequireTerminal(SceneOrdinaryCombatEventKind.Completed, 10, 1600);
    }

    private static void InterruptTail(bool death, int maximumMilliseconds = 2400)
    {
        var state = new State(maximumMilliseconds);
        state.At(100); state.At(300); state.At(400);
        if (death)
            Require(state.World.TryCommitPlayerHealth(state.Player,
                actor => new ScenePersistedHealth<bool>(true, 0, actor.MaxHp), out _), "Actual in-memory death failed.");
        else
            Require(state.World.MovePlayer(state.Player, new(.1f, 0)), "Actual movement interruption failed.");
        state.World.DispatchPlayerTargetSkills();
        state.RequireTerminal(SceneOrdinaryCombatEventKind.Cancelled, 0, 400);
        state.At(1400);
        Require(state.Terminals.Length == 1, "An interrupted tail later emitted a normal completion.");
    }

    private static void OrdinarySkillRetainsItsLifecycle()
    {
        var state = new State(keeping: false);
        state.At(100); state.At(300); state.At(800);
        Require(state.Hits == 2 && state.Starts == 1 && state.Terminals.Length == 0,
            "The keeping tail changed ordinary skill completion or emitted a keeping terminal.");
    }

    private sealed class State
    {
        private readonly Clock clock = new();
        public SharedSceneInstance World { get; }
        public ScenePlayerLease Player { get; }
        public uint OriginalTarget { get; }
        public int Costs { get; private set; }
        public State(int maximumMilliseconds = 2400, bool keeping = true, bool extraTarget = false)
        {
            World = new(new("keeping-end-boundary-clock"), extraTarget
                ? [new(1, 1, new(4, 0), IsOffensiveTarget: true, InitialMaxHp: 10000, InitialLevel: 1, BodyRadius: .5f),
                   new(2, 2, new(5, 0), IsOffensiveTarget: true, InitialMaxHp: 10000, InitialLevel: 1, BodyRadius: .5f)]
                : [new(1, 1, new(4, 0), IsOffensiveTarget: true, InitialMaxHp: 10000, InitialLevel: 1, BodyRadius: .5f)],
                clock, combatRandom: new FixedRandom());
            Require(PlayerOffensiveCacheSnapshot.TryCreate(CharacterInitialProfile.Create(4), out var cache), "Cache unavailable.");
            Player = World.RegisterPlayer(1, 1, new(0, 0), 351, 351, offensiveCache: cache);
            var actor = World.Snapshot().Actors.Where(a => a.Kind == SceneActorKind.Biology).OrderBy(a => a.ActorId).First();
            OriginalTarget = actor.ActorId;
            Require(World.TryGetBiologyCombatTarget(Player, actor.ActorId, out var target), "Target unavailable.");
            var runtime = World.CreateOrdinarySpellEffectRuntime(_ => new(null, "No roots in clock boundary test"), new FixedRandom());
            var owners = new List<CombatEffectEntity> { new(Player.ActorId, Player.Token) };
            foreach (var biology in World.Snapshot().Actors.Where(a => a.Kind == SceneActorKind.Biology))
            {
                Require(World.TryGetBiologyCombatTarget(Player, biology.ActorId, out var current), "Live memory target unavailable.");
                owners.Add(new(current!.Actor.ActorId, current.Incarnation));
            }
            Require(World.TryEnsureCombatEffectOwners(runtime, owners), "Owners unavailable.");
            var attributes = new CandidatePlayerMeleeTarget(1, 1, 0, 0);
            var definition = new CurrentTargetedSkillDefinition(60010, 4, 2190, 60010, 0, 0, 10, 0, 0, 1,
                new(100, 0, 0, 0, 0, 0, 0, 0, 0), "clock-only-spell", "clock-only-formula", [])
                { Presentation = new(0, 0, 1), DefinitionFlags = keeping ? 1UL << 36 : 0 };
            var profile = new ScenePlayerTargetSkillProfile(definition, new(1, 1, 100, 0, 100, 0, 0), cache!,
                [TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(300)], 0, 0, 10, "keeping Motion End boundary")
            {
                EffectKeys = [false, false], AnimationDuration = TimeSpan.FromMilliseconds(800),
                KeepingInterval = keeping ? TimeSpan.FromMilliseconds(800) : null,
                KeepingMaximumDuration = keeping ? TimeSpan.FromMilliseconds(maximumMilliseconds) : null,
                KeepingTargets = keeping ? new(10, new Dictionary<uint, CandidatePlayerMeleeTarget> { [1] = attributes, [2] = attributes },
                    current => current.IsComplete, "qualified live memory target") : null,
                OrderedEffects = new(runtime, (context, _) => new(context.Profile.Attacker, attributes,
                    new(false, 0, 0, 0, short.MaxValue, 0, 0, 0, false, 0, 0, 0, "memory clock only")),
                    (_, _) => [], "ordered no-root memory clock")
            };
            Require(World.TryBeginPlayerTargetSkill(Player, target!, attributes, profile,
                () => { Costs++; return new(true); }, out _) is null, "Clock-only cast admission failed.");
        }

        public void At(int milliseconds)
        {
            clock.Set(TimeSpan.FromMilliseconds(milliseconds));
            World.DispatchPlayerTargetSkills();
        }
        private IReadOnlyList<ScenePlayerTargetSkillEvent> Events => World.Snapshot().PlayerSkillEvents!;
        public int Starts => Events.Count(e => e.Kind == SceneOrdinaryCombatEventKind.Started);
        public int Hits => Events.Count(e => e.Kind == SceneOrdinaryCombatEventKind.CutCommitted);
        public ScenePlayerTargetSkillEvent[] Terminals => Events.Where(e =>
            e.Kind is SceneOrdinaryCombatEventKind.Completed or SceneOrdinaryCombatEventKind.Cancelled).ToArray();
        public void RequireTerminal(SceneOrdinaryCombatEventKind kind, byte reason, int atMilliseconds)
        {
            var terminal = Terminals;
            Require(terminal.Length == 1 && terminal[0].Kind == kind
                && terminal[0].At == TimeSpan.FromMilliseconds(atMilliseconds), "Terminal kind/time did not match the actual boundary.");
            var raw = TargetedSkillEventPackets.FromEvent(terminal[0]).Single();
            Require(raw.Length == 9 && BinaryPrimitives.ReadUInt16LittleEndian(raw) == 63186
                && BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(2)) == Player.ActorId && raw[8] == reason,
                "Native terminal identity/reason changed.");
        }
    }

    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private sealed class FixedRandom : ICandidateOrdinaryMeleeRandom { public int Next(int bound) => 0; }
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Set(TimeSpan value)
        {
            Require(value.Ticks >= ticks, "Clock cannot move backwards.");
            ticks = value.Ticks;
        }
    }
}
