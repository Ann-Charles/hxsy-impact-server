using System.Collections;
using System.Reflection;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class SharedSceneFuryIntegrationTests
{
    public static Task Run()
    {
        var definition = LoadCurrentDefinition();
        VerifyAreaAndCommittedState(definition);
        VerifyKilledMainTargetStopsSkill(definition);
        VerifyBusyTierAndFirstImpact(definition);
        VerifyKilledMainTargetStopsOrdinaryResources(definition);
        VerifyBusyAreaQualificationRetriesFirstImpact(definition);
        VerifyDeathDiscardsUncommittedTier(definition);
        return Task.CompletedTask;
    }

    private static void VerifyDeathDiscardsUncommittedTier(CurrentFuryDefinition definition)
    {
        var f = new Fixture(definition) { RecalculateBusy = true };
        f.Start();
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(f.World.DispatchPlayerFury() is { Updates: 0, Faults.Count: 1 },
            "A busy tier was published before the death boundary.");
        Require(f.World.TryCommitPlayerHealth(f.Player,
            actor => new ScenePersistedHealth<bool>(true, 0, actor.MaxHp), out _), "Busy Fury death failed to commit HP.");
        f.RecalculateBusy = false;
        var scene = f.World.Snapshot();
        var state = scene.PlayerFurySnapshots!.Single(s => s.OwnLease == f.Player);
        Require(scene.Actors.Single(a => a.ActorId == f.Player.ActorId).CurrentHp == 0
            && state.Value == 0 && state.ActiveTierEffectId is null && (state.Profile is null || state.Profile.CurrentHp == 0)
            && scene.PlayerFuryEvents!.All(e => e.Update.EffectCommands.All(command => !command.Add))
            && f.World.ReadPlayerAttributes(f.Player)!.Channels.Keys.All(id => !id.StartsWith("buff.fury.", StringComparison.Ordinal)),
            "Death retried a previously uncommitted tier add, retained its contribution or resurrected the actor.");
    }

    private static void VerifyAreaAndCommittedState(CurrentFuryDefinition definition)
    {
        var f = new Fixture(definition);
        f.Start();
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(f.World.DispatchPlayerFury() is { Updates: 1, Faults.Count: 0 }, "The actual Fury tier failed to commit.");
        Require(f.World.DispatchPlayerTargetSkills() == 1, "The qualified first impact was not committed.");
        var snapshot = f.World.Snapshot();
        var effects = snapshot.PlayerEffectDamageEvents!;
        var expected = CandidatePlayerTargetSkillDamage.ResolveEffectDamage(f.Attacker, new(1, 1, 0, 0),
            f.DamageInputs, CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects,
            CandidatePlayerMeleeParameters.V15Defaults, new ZeroRandom()).ResolvedDamage;
        Require(expected > 1 && effects.Count == 5 && effects.All(e => e.Presentation == new CurrentEffectDamagePresentation(51245, 0, 0)),
            "The real fourth-tier consumer lost multiple actual effect commits or native metadata.");
        Require(f.Hp(2) == 1000 - expected && f.Hp(3) == 1000 - expected && f.Hp(4) == 0
            && f.Hp(10) == 1000 - expected && f.Actor(10).AiState is null,
            "Caster-centered radius selection, inclusive boundary or lethal damage differs.");
        Require(effects.Single(e => e.TargetActorId == f.ActorId(4)).HealthChange is { ActualDamage: 1, Death: not null }
            && f.World.ReadBiologyDeaths().Count == 1, "Overkill created duplicated death or used uncommitted damage.");
        foreach (var id in new uint[] { 5, 6, 7, 8, 9 })
            Require(f.Hp(id) == 1000, "NPC, padded range, move-invulnerability, unknown effects or protection entered the area effect.");
        Require(f.Actor(2).AiState?.TargetIdentity == new SceneOrdinaryAiTargetIdentity(f.Player.ActorId, f.Player.Token)
            && Threat(f.World, f.ActorId(2)) == expected,
            "Effect damage did not create actual committed threat under the player's exact lease.");
        Require(f.HookCalls == 1 && f.ImpactCalls == 1 && f.World.DispatchPlayerTargetSkills() == 0
            && f.World.Snapshot().PlayerEffectDamageEvents!.Count == 5,
            "A completed cut replayed its attack trigger, resource commit or effect journal.");
    }

    private static void VerifyKilledMainTargetStopsSkill(CurrentFuryDefinition definition)
    {
        var f = new Fixture(definition, mainHp: 1);
        f.Start();
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        _ = f.World.DispatchPlayerFury();
        Require(f.World.DispatchPlayerTargetSkills() == 0 && f.Hp(1) == 0 && f.ImpactCalls == 0,
            "An attack-trigger kill still wore the weapon or committed the base skill.");
        var snapshot = f.World.Snapshot();
        Require(snapshot.PlayerSkillEvents!.Count == 1
            && snapshot.PlayerSkillEvents[0].Kind == SceneOrdinaryCombatEventKind.Started
            && snapshot.PlayerEffectDamageEvents!.Count(e => e.TargetActorId == f.ActorId(1)) == 1
            && f.World.ReadBiologyDeaths().Count(d => d.Death.ActorId == f.ActorId(1)) == 1,
            "A main-victim trigger kill published a false skill result or repeated death.");
        Require(f.World.DispatchPlayerTargetSkills() == 0 && f.HookCalls == 1,
            "The cancelled skill repeated its lethal trigger batch.");
    }

    private static void VerifyBusyTierAndFirstImpact(CurrentFuryDefinition definition)
    {
        var f = new Fixture(definition) { RecalculateBusy = true, ImpactBusy = true };
        f.Start();
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(f.World.DispatchPlayerFury() is { Updates: 0, Faults.Count: 1 } first
            && first.Faults[0].Retryable, "SQLite busy did not retain a retryable Fury update.");
        var before = f.World.Snapshot();
        Require(before.PlayerFurySnapshots!.Single() is { ActiveTierEffectId: null, Profile: null, Value: 100 }
            && before.PlayerFuryEvents!.All(e => e.Update.EffectCommands.Count == 0)
            && f.World.PlayerFuryAttackPercent(f.Player) == 0 && f.ActorPlayer.OffensiveCache!.WeaponDamage1 == 100,
            "An uncommitted tier or recalculation escaped through the snapshot/cache.");
        Require(f.World.DispatchPlayerTargetSkills() == 0 && f.HookCalls == 0 && f.ImpactCalls == 0
            && f.World.Snapshot().PlayerEffectDamageEvents!.Count == 0,
            "A pending Fury transaction swallowed or prematurely ran first-impact hooks.");
        f.RecalculateBusy = false;
        Require(f.World.DispatchPlayerFury() is { Updates: 1, Faults.Count: 0 }
            && f.World.Snapshot().PlayerFurySnapshots!.Single().ActiveTierEffectId == definition.Tiers[^1].EffectId
            && f.ActorPlayer.OffensiveCache!.WeaponDamage1 == 105,
            "The same pending Fury update failed to commit its tier and attributes together.");
        Require(f.World.DispatchPlayerTargetSkills() == 0 && f.HookCalls == 1 && f.ImpactCalls == 1,
            "First impact did not defer a retryable weapon transaction after the attack effect.");
        var effectCount = f.World.Snapshot().PlayerEffectDamageEvents!.Count;
        var beforeHp = f.Hp(1);
        Require(effectCount == 5 && beforeHp < 1000 && f.World.Snapshot().PlayerSkillEvents!.Count == 1,
            "The effect phase or failed resource phase published an invalid base result.");
        f.ImpactBusy = false;
        Require(f.World.DispatchPlayerTargetSkills() == 1 && f.HookCalls == 1 && f.ImpactCalls == 2
            && f.World.Snapshot().PlayerEffectDamageEvents!.Count == effectCount && f.Hp(1) < beforeHp,
            "Weapon retry lost the actual cut or repeated an already committed trigger effect.");
    }

    private static void VerifyKilledMainTargetStopsOrdinaryResources(CurrentFuryDefinition definition)
    {
        var f = new Fixture(definition, mainHp: 1);
        f.PrimeFuryForOrdinary();
        var qualificationCalls = 0;
        var attackResourceCalls = 0;
        var before = f.World.Snapshot();
        var error = f.World.TryBeginPlayerOrdinaryAttack(f.Player, f.MainTarget, new(1, 1, 0, 0),
            f.OrdinaryProfile(), () => { qualificationCalls++; return new(true); }, out var plan,
            attackResources: () => { attackResourceCalls++; return new(false); });
        Require(error is null && plan is null && qualificationCalls == 1 && attackResourceCalls == 0
            && f.HookCalls == 1 && f.Hp(1) == 0,
            "A successful ordinary attack-trigger kill created a base plan or ran actual weapon-wear resources.");
        var snapshot = f.World.Snapshot();
        Require(snapshot.PlayerOrdinaryEvents!.Count == 0
            && snapshot.PlayerSkillEvents!.Count == before.PlayerSkillEvents!.Count
            && snapshot.PlayerEffectDamageEvents!.Count(e => e.TargetActorId == f.ActorId(1)) == 1
            && f.World.ReadBiologyDeaths().Count(d => d.Death.ActorId == f.ActorId(1)) == 1,
            "An effect-only ordinary action published Started/base slices or repeated its main-victim death.");
        Require(f.World.DispatchPlayerOrdinaryCombat() == 0 && attackResourceCalls == 0 && f.HookCalls == 1,
            "An ordinary trigger kill left a delayed base slice or resource commit behind.");
    }

    private static void VerifyBusyAreaQualificationRetriesFirstImpact(CurrentFuryDefinition definition)
    {
        var f = new Fixture(definition) { AreaQualificationBusy = true, ProbeQualificationReentry = true };
        f.Start(); f.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(f.World.DispatchPlayerFury() is { Updates: 1, Faults.Count: 0 },
            "The source tier failed before the area qualification retry case.");
        var before = f.World.Snapshot();
        Require(f.World.DispatchPlayerTargetSkills() == 0 && f.HookCalls == 1 && f.ImpactCalls == 0
            && f.AreaQualificationCalls == 1 && f.BlockedQualificationReentries == 1 && f.WholeEffectWorldReads == 1,
            "SQLite busy consumed the attack trigger/wear phase or guarded the entire effect closure instead of its predicate.");
        var busy = f.World.Snapshot();
        Require(busy.PlayerEffectDamageEvents!.Count == 0 && busy.PlayerSkillEvents!.Count == 1
            && busy.PlayerSkillEvents[0] is { Kind: SceneOrdinaryCombatEventKind.Started, WeaponResources: null }
            && busy.Actors.All(actor => before.Actors.Single(old => old.ActorId == actor.ActorId).CurrentHp == actor.CurrentHp),
            "A busy source qualification published effect/base HP or weapon resources before the successful retry.");

        f.AreaQualificationBusy = false;
        Require(f.World.DispatchPlayerTargetSkills() == 1 && f.HookCalls == 2 && f.ImpactCalls == 1
            && f.AreaQualificationCalls == 2 && f.BlockedQualificationReentries == 2 && f.WholeEffectWorldReads == 2,
            "The same pending impact failed to retry its whole area effect after source qualification became available.");
        var committed = f.World.Snapshot();
        Require(committed.PlayerEffectDamageEvents!.Count == 5 && committed.PlayerSkillEvents!.Count == 2
            && committed.PlayerSkillEvents[^1] is
            {
                Kind: SceneOrdinaryCombatEventKind.CutCommitted,
                HealthChange.ActualDamage: > 0
            } && f.Hp(1) < before.Actors.Single(actor => actor.ActorId == f.ActorId(1)).CurrentHp,
            "The successful retry omitted the real area HP commits or the base cut.");
        Require(f.World.DispatchPlayerTargetSkills() == 0 && f.HookCalls == 2 && f.ImpactCalls == 1
            && f.World.Snapshot().PlayerEffectDamageEvents!.Count == 5,
            "A retried source predicate caused duplicate area damage, base cuts or wear resources.");
    }

    private static CurrentFuryDefinition LoadCurrentDefinition()
    {
        var catalog = new ClientCurrentFuryCatalog(new(Path.Combine("work", "runtime", "sqlite", "impact_client_18_0_1_58.db"),
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388"));
        Require(catalog.TryGetDefinition(out var value, out var reason), reason ?? "The current Fury definition is missing.");
        return value!;
    }

    private sealed class Fixture
    {
        public Clock Clock { get; } = new();
        public SharedSceneInstance World { get; }
        public ScenePlayerLease Player { get; }
        public CharacterInitialProfile Profile { get; private set; } = CharacterInitialProfile.Create(4) with
        { DerivedField72 = 100, DerivedField76 = 0, DerivedField32 = 0, DerivedField48 = 100, DerivedField52 = 0 };
        public CandidatePlayerSkillAttacker Attacker => new(1, 1, checked((int)Profile.DerivedField72), 0, 100, 0, 0);
        public CandidatePlayerSkillDamageInputs DamageInputs { get; }
        public int HookCalls { get; private set; }
        public int ImpactCalls { get; private set; }
        public bool RecalculateBusy { get; set; }
        public bool ImpactBusy { get; set; }
        public bool AreaQualificationBusy { get; set; }
        public bool ProbeQualificationReentry { get; set; }
        public int AreaQualificationCalls { get; private set; }
        public int BlockedQualificationReentries { get; private set; }
        public int WholeEffectWorldReads { get; private set; }
        public SceneBiologyCombatTarget MainTarget => main;
        private readonly SceneBiologyCombatTarget main;
        private readonly ScenePlayerTargetSkillProfile skill;

        public Fixture(CurrentFuryDefinition definition, uint mainHp = 1000)
        {
            var ai = new SceneOrdinaryAiProfile(2, 4, 2, .5f, 45,
                SceneOrdinaryAiGuardDefault.V15Ordinary45, SceneOrdinaryAiReturnPolicy.GroupNoneBirth,
                new(false, true, false, false, false));
            var specs = new (uint Id, ScenePoint Position, uint Hp, bool Enemy, bool Ai, ulong Flags)[]
            {
                (1,new(4,0),mainHp,true,true,0), (2,new(0,5),1000,true,true,0),
                (3,new(6,0),1000,true,true,0), (4,new(3,0),1,true,true,0),
                (5,new(6.01f,0),1000,true,true,0), (6,new(1,0),1000,false,false,0),
                (7,new(2,0),1000,true,true,0), (8,new(2.5f,0),1000,true,true,0),
                (9,new(3.5f,0),1000,true,true,0x8000), (10,new(1.5f,0),1000,true,false,0)
            };
            var targets = new Dictionary<uint, CandidatePlayerMeleeTarget>();
            foreach (var spec in specs)
                if (CandidateFuryAreaTargetPolicy.TryCreate(Biology(spec.Id, spec.Flags, spec.Enemy), out var typed, out _))
                    targets.Add(spec.Id, typed!.Attributes);
            World = new(new("fury-integration"), specs.Select(spec => new LocalScenePlacement(spec.Id, spec.Id, spec.Position,
                IsOffensiveTarget: spec.Enemy, InitialMaxHp: spec.Hp, InitialLevel: 1,
                AiProfile: spec.Ai ? ai : null, DeathCleanupProfile: new(false))), Clock,
                combatRandom: new ZeroRandom());
            Require(PlayerOffensiveCacheSnapshot.TryCreate(Profile, out var cache), "The initial source cache failed.");
            Player = World.RegisterPlayer(1, 1, new(0, 0), Profile.CurrentHp, Profile.MaxHp, offensiveCache: cache);
            SetState(World, ActorId(7), "MovingInvulnerable", true);
            SetState(World, ActorId(8), "KnownEnchants", new SceneKnownEnchantState(false, new Dictionary<uint, ushort>()));
            var child = definition.Tiers[^1].OnAttack!.Damage;
            DamageInputs = child.ToDamageInputs(36);
            Require(World.RegisterPlayerFury(Player, new(definition,
                new(6, definition.Tiers.Select(t => t.EffectId).ToArray(), "explicit V15 candidate decay", "current canonical family"),
                () => SceneKnownEnchantState.KnownEmpty, rate =>
                {
                    if (RecalculateBusy) throw new SqliteException("injected Fury recalculation busy", 5);
                    Profile = Profile with { DerivedField72 = checked((uint)MathF.Round(100f * ((100f + rate) / 100f), MidpointRounding.AwayFromZero)) };
                    return new(Profile, Attacker);
                }, targets, request =>
                {
                    HookCalls++;
                    _ = World.Snapshot(); WholeEffectWorldReads++;
                    return World.ExecutePlayerFuryArea(Player, request, DamageInputs, SourceEffectsQualified);
                })), "The actual Fury owner failed to register.");
            Require(World.TryGetBiologyCombatTarget(Player, ActorId(1), out var target), "The main target capability failed.");
            main = target!;
            var spell = new CurrentTargetedSkillDefinition(51501, 4, 2029, 51501, 10, 0, 10, 0, 0, 1,
                new(100, 0, 0, 0, 0, 0, 0, 0, 0), "synthetic-spell", "synthetic-formula", [])
            { Presentation = new(0, 0, 1) };
            skill = new(spell, Attacker, cache!, [TimeSpan.FromSeconds(1)], 10, 0, 10, "explicit synthetic timing and valid source/target");
        }

        public void Start() => Require(World.TryBeginPlayerTargetSkill(Player, main, new(1, 1, 0, 0), skill,
            () => new(true), out _, furyDelta: 100, impactCommit: (_, _) =>
            {
                ImpactCalls++;
                if (ImpactBusy) throw new SqliteException("injected first-impact wear busy", 5);
                Require(PlayerOffensiveCacheSnapshot.TryCreate(Profile, out var cache), "The post-resource source cache failed.");
                return new(true, Profile, Attacker, cache);
            }) is null, "The primed qualified cast was rejected.");

        public void PrimeFuryForOrdinary()
        {
            Require(World.TryGetBiologyCombatTarget(Player, ActorId(2), out var target),
                "The independent Fury priming target was unavailable.");
            Require(World.TryBeginPlayerTargetSkill(Player, target!, new(1, 1, 0, 0), skill,
                () => new(true), out _, furyDelta: 100) is null, "The Fury priming cast was rejected.");
            Clock.Advance(TimeSpan.FromSeconds(1));
            Require(World.DispatchPlayerTargetSkills() == 1 && HookCalls == 0 && Hp(1) == 1
                && World.DispatchPlayerFury() is { Updates: 1, Faults.Count: 0 },
                "The completed priming cast did not preserve the ordinary main target and activate Fury independently.");
        }

        public ScenePlayerOrdinaryAttackProfile OrdinaryProfile()
        {
            var timeline = new MotionTimelineDefinition("synthetic", 1020, 2, "synthetic", "synthetic", 1,
                [], [new(.4f, "hit_l", "synthetic-hit", 1, []), new(1, "end", "synthetic-end", 2, [])],
                "synthetic", "synthetic", 1, "synthetic", "synthetic");
            var slices = CandidateOrdinaryAttackTiming.CreateSlices(new(0, 0, 0, 20, 20), timeline,
                TimeSpan.Zero, CandidateMotionTimeQuantization.TruncateCurrentSecondsToV15Tenths);
            return new(new(1, checked((int)Profile.DerivedField72), 0, 100, 0, 0, 0), slices,
                20, 10, "explicit ordinary trigger/resource fixture", ActorPlayer.OffensiveCache!);
        }

        private bool SourceEffectsQualified()
        {
            AreaQualificationCalls++;
            if (ProbeQualificationReentry)
            {
                var blocked = false;
                try { _ = World.Snapshot(); }
                catch (InvalidOperationException error) when (error.Message.Contains("cannot reenter the shared scene", StringComparison.Ordinal))
                { blocked = true; BlockedQualificationReentries++; }
                Require(blocked, "The source effects qualification predicate reentered the world.");
            }
            if (AreaQualificationBusy) throw new SqliteException("injected source effects qualification busy", 5);
            return true;
        }

        public uint ActorId(uint biology) => World.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Biology && a.BiologyId == biology).ActorId;
        public SharedSceneActor Actor(uint biology) => World.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Biology && a.BiologyId == biology);
        public SharedSceneActor ActorPlayer => World.Snapshot().Actors.Single(a => a.ActorId == Player.ActorId);
        public uint Hp(uint biology) => Actor(biology).CurrentHp;
    }

    private static SceneBiologyDefinition Biology(uint id, ulong flags, bool enemy)
    {
        var fields = Enumerable.Repeat("", 71).ToArray(); fields[10] = enemy ? "5" : "3";
        var ai = new CandidateAiRuntimeDefinition(id, 0, 0, true, 0, 0, true, 0, true, 0, 0,
            id.ToString(), 1, "synthetic-ai", "synthetic", "synthetic-sha", []);
        return new(id, "Synthetic", null, "1", fields, TemplateMaxHp: 1000, TemplateLevel: 1,
            CandidateAiMovement: new(id, 2, 4, id.ToString(), 1, "synthetic-ai", "synthetic", "synthetic-sha", [], ai),
            TemplateFlags: flags, CandidateCombat: new(id, 20, false, 10, false, 0, true,
                id.ToString(), 1, "synthetic-biology", "synthetic", "synthetic-sha", "resource", []));
    }

    // Fault injection only: there are no production movement-effect or unknown-
    // state producers in this ordinary world yet, and test access is not a runtime API.
    private static object Entry(SharedSceneInstance world, uint actor)
        => ((IDictionary)typeof(SharedSceneInstance).GetField("actors", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(world)!)[actor]!;
    private static void SetState(SharedSceneInstance world, uint actor, string property, object value)
    { var entry = Entry(world, actor); entry.GetType().GetProperty(property)!.SetValue(entry, value); }
    private static long Threat(SharedSceneInstance world, uint actor)
    { var entry = Entry(world, actor); return ((IDictionary)entry.GetType().GetProperty("Threats")!.GetValue(entry)!).Values.Cast<long>().Single(); }

    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(TimeSpan duration) => ticks += duration.Ticks;
    }
    private sealed class ZeroRandom : ICandidateOrdinaryMeleeRandom { public int Next(int bound) => 0; }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
