using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static partial class SharedScenePlayerTargetSkillTests
{
    public static async Task VerifyPeriodicHealthAndSpellGroups()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var catalog = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var effects = new CurrentSkillEffectCatalog(resources);
        var template = catalog.Get(51505).Program!;
        Require(template.Gaps.Count == 0 && template.PeriodicHealth.Count == 1, "Current base-only3001 failed compilation.");
        Require(catalog.Get(51606).Program!.PeriodicHealth.Single() is { MinimumAttackRate: -5, MaximumAttackRate: -5 },
            "3001 did not retain its complete current attack term.");
        var canonicalGroups = catalog.Get(51205).Program!;
        Require(canonicalGroups.SpellGroups.Select(c => c.Group).Contains((ushort)52101), "2217 group key was truncated or treated as effect ID.");
        Require(!effects.TryQualifyOrdinarySpellTarget(new(true, new Dictionary<uint, ushort> { [51205] = 1 }), out _),
            "An external2217 marker fabricated an empty group owner.");
        Require(CandidateSpellGroupDamage.Apply(19, 5, false) == 19
            && CandidateSpellGroupDamage.Apply(19, 5, true) == 19
            && CandidateSpellGroupDamage.Apply(101, 15, false) == 116
            && CandidateSpellGroupDamage.Apply(101, 15, true) == 116, "2217 truncated at the wrong damage stage.");
        var countRandom = new PeriodicRandom();
        var writes = 0; bool busy = false;
        var authority = ScenePlayerCombatAuthority.QualifiedRuntimeAttributes((_, before, hp) =>
        {
            writes++;
            if (busy) throw new SqliteException("periodic fixture busy", 5);
            return new(true, hp, before.MaxHp);
        });
        var f = new Fixture(combatRandom: countRandom, combatAuthority: authority);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var attributes = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var armor = StarterInventory.ForClass(4).Select((v, i) => new InventoryItem(i + 1, 1, 1,
            v.Slot, v.TemplateId, 1, v.Durability, v.BindFlags, v.Field58)).ToArray();
        var profile = attributes.Rebuild(CharacterInitialProfile.Create(4) with { CurrentHp = 100 },
            new InventorySnapshot([new(0, 30), new(1, 18, InventoryContainerKind.Equipment)], armor)).Profile;
        Require(f.World.TryCommitPlayerHealth(f.Player, _ => new ScenePersistedHealth<bool>(true, profile.CurrentHp, profile.MaxHp, profile), out _),
            "Periodic compiled source core failed.");
        f.Profile = f.Profile with { SourceCache = f.World.ReadPlayerAttributes(f.Player)!.Offensive! };
        var caster = new CombatEffectEntity(f.Player.ActorId, f.Player.Token);
        var target = new CombatEffectEntity(f.Target.Actor.ActorId, f.Target.Incarnation);
        var group = template with
        {
            Definition = template.Definition with { EffectId = 900041, RawMaximumStack = 3, PeriodTenths = 0 },
            PeriodicHealth = [], PeriodicHealthBasis = null,
            SpellGroups = [new(1, f.Profile.Definition.SpellGroup, 50)]
        };
        var dot = template with { Definition = template.Definition with { EffectId = 900042, PeriodTenths = 10 },
            PeriodicHealth = [new(1, -100, -100)], PeriodicHealthBasis = _ => 10 };
        var hot = dot with { Definition = dot.Definition with { EffectId = 900043, Kind = 1 },
            PeriodicHealth = [new(1, 100, 100)] };
        var programs = new Dictionary<uint, CandidateCombatEffectProgram> { [900041] = group, [900042] = dot, [900043] = hot };
        var runtime = new CandidateCombatEffectRuntime(id => new(programs[id], null), (_, _, _) => null, _ => 0);
        runtime.RegisterOwner(caster, SceneKnownEnchantState.KnownEmpty);
        runtime.RegisterOwner(target, SceneKnownEnchantState.KnownEmpty);
        void Add(uint id, CombatEffectEntity recipient, int duration = 25)
        {
            var proposal = runtime.PrepareBatch([new(id, caster, recipient, 1, 1, duration)], f.World.Snapshot().Elapsed);
            Require(f.World.TryCommitCombatEffectState(proposal), "Periodic/group grant failed: "
                + string.Join(';', f.World.ReadCombatEffectFaults().Select(v => v.Reason)));
        }
        Add(900041, target, 30); Add(900041, target, 30);
        Require(runtime.ReceivedSpellGroupRate(target, f.Profile.Definition.SpellGroup) == 100
            && runtime.ReceivedSpellGroupRate(target, 52101) == 0, "Group stacks leaked to unrelated skills.");
        Require(f.Begin(() => new(true), out _) is null, "Group damage skill reservation failed.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        var cuts = f.World.DispatchPlayerTargetSkills();
        var groupEvent = f.World.Snapshot().PlayerSkillEvents!.LastOrDefault(e => e.Kind == SceneOrdinaryCombatEventKind.CutCommitted);
        Require(cuts == 1 && groupEvent?.Plan.Result?.Inputs?.ReceivedSpellGroupRate == 100
            && groupEvent.HealthChange is { ActualDamage: > 0 } && f.Hp == groupEvent.HealthChange.AfterHp,
            "Target group contribution did not reach the real skill formula: " + f.Hp + "; "
            + string.Join(';', f.World.ReadPlayerTargetSkillFaults().Select(v => v.Reason)));
        f.Clock.Advance(TimeSpan.FromMilliseconds(200)); _ = f.World.DispatchPlayerTargetSkills();
        var removal = runtime.PrepareRemoval(target, [900041]);
        Require(f.World.TryCommitCombatEffectState(removal) && runtime.ReceivedSpellGroupRate(target, f.Profile.Definition.SpellGroup) == 0,
            "Group removal did not roll back the captured stack delta.");
        Add(900042, target);
        await using var view = await Transport.Open(f.Scene, f.Player);
        Require(await view.Refresh(), "Periodic observer failed to initialize."); _ = await view.Drain();
        var hpBefore = f.Hp;
        f.Clock.Advance(TimeSpan.FromSeconds(1)); var snapshot = f.World.Snapshot();
        Require(f.Hp == hpBefore - 10 && snapshot.PlayerEffectDamageEvents!.Last().HealthChange.ActualDamage == 10,
            "Periodic damage did not commit through shared health.");
        Require(await view.Refresh(), "Periodic result publication failed.");
        var packets = await view.Drain();
        Require(packets.Count(p => Id(p) == MeleeAttributeResultPackets.Message) == 1
            && !packets.Any(p => Id(p) == ActorStatePackets.PropertyDeltaMessage), "Periodic HP was omitted or applied twice in transport.");
        var held = f.Hp; _ = f.World.Snapshot(); Require(f.Hp == held, "Observers repeated a periodic tick.");
        f.Clock.Advance(TimeSpan.FromSeconds(1)); _ = f.World.Snapshot();
        f.Clock.Advance(TimeSpan.FromMilliseconds(500)); _ = f.World.Snapshot();
        Require(f.Hp == hpBefore - 30 && runtime.Snapshot(target).Count == 0, "Final partial-period tick was lost or expiry retained its state.");
        Add(900043, caster, 10);
        var selfBefore = f.World.Snapshot().Actors.Single(a => a.ActorId == caster.ActorId).CurrentHp;
        busy = true; f.Clock.Advance(TimeSpan.FromSeconds(1)); snapshot = f.World.Snapshot();
        var rngBeforeRetry = countRandom.Calls;
        Require(snapshot.Actors.Single(a => a.ActorId == caster.ActorId).CurrentHp == selfBefore && runtime.Snapshot(caster).Count == 1,
            "Failed HOT persistence published health or expired its effect.");
        busy = false; snapshot = f.World.Snapshot();
        Require(snapshot.Actors.Single(a => a.ActorId == caster.ActorId).CurrentHp == selfBefore + 10
            && runtime.Snapshot(caster).Count == 0 && countRandom.Calls == rngBeforeRetry && writes >= 2,
            "HOT retry rerolled, double-applied or dropped the final tick.");
        Require(await view.Refresh(), "HOT native publication failed.");
        packets = await view.Drain();
        var hotPacket = EffectDamagePackets.CommittedHp(caster.ActorId, caster.ActorId,
            snapshot.PlayerEffectDamageEvents!.Last().HealthChange, snapshot.PlayerEffectDamageEvents!.Last().Presentation);
        Require(packets.Any(p => p.SequenceEqual(hotPacket)), "Positive HP delta did not use the common effect result publisher.");
        programs[900042] = dot with { PeriodicHealthBasis = _ => 10000 };
        Add(900042, target, 10);
        var beforeDeath = f.Hp;
        f.Clock.Advance(TimeSpan.FromSeconds(1)); snapshot = f.World.Snapshot();
        var terminal = snapshot.PlayerEffectDamageEvents!.Last();
        Require(terminal.HealthChange.AfterHp == 0 && terminal.HealthChange.ActualDamage == beforeDeath
            && terminal.HealthChange.Death?.KillerActorId == caster.ActorId
            && f.World.OwnsPlayerEffectDamageTarget(terminal), "Periodic lethal clamp bypassed shared death/credit or target incarnation.");
        Require(CandidatePeriodicHealthMath.Resolve(new(1, 900042, 3, -50, -50, 1, null),
            10000, 1, 1, 150, 100, 0, 0, 0, new ConstantRandom()).SignedChange == -3,
            "3001 float32 endpoint rounding/negative-only critical order changed.");
        VerifyPeriodicCommonSnapshot(resources, profile);
        VerifyPeriodicAttackTerms(resources, profile);
        VerifyMultiplePeriodicOwners(resources, profile);
        Console.WriteLine("3001 real scene tick/final tick/SQLite retry/TCP HP delta and2217 target group damage/stack/rollback PASS.");
    }

    private static void VerifyPeriodicCommonSnapshot(ClientResourceCatalog resources, CharacterInitialProfile profile)
    {
        var catalog = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var basis = catalog.Get(51505).Program!;
        bool busy = false;
        var random = new PeriodicRandom();
        var authority = ScenePlayerCombatAuthority.QualifiedRuntimeAttributes((_, before, hp) =>
        {
            if (busy) throw new SqliteException("shared periodic fixture busy", 5);
            return new(true, hp, before.MaxHp);
        });
        var f = new Fixture(combatRandom: random, combatAuthority: authority);
        Require(f.World.TryCommitPlayerHealth(f.Player, _ => new ScenePersistedHealth<bool>(true, profile.CurrentHp, profile.MaxHp, profile), out _),
            "Shared periodic fixture failed to publish its core.");
        var caster = new CombatEffectEntity(f.Player.ActorId, f.Player.Token);
        var macro = new CurrentCombatEffectMacro(1, 2142, ["2", "0", "100", "50", "0", "0"], new(2142, [2, 0, 100, 50, 0, 0]));
        var critical = catalog.CommandFactory.Compile(basis.Definition with
            { EffectId = 900044, PeriodTenths = 0, Flags = 0, ConflictGroup = 0, Macros = [macro], EventMacroSlots = [] });
        var dot = basis with { Definition = basis.Definition with { EffectId = 900045, Flags = 0, ConflictGroup = 0, PeriodTenths = 10 },
            PeriodicHealth = [new(1, -100, -100)], PeriodicHealthBasis = _ => 10 };
        var graph = new Dictionary<uint, CandidateCombatEffectProgram> { [900044] = critical, [900045] = dot };
        var runtime = new CandidateCombatEffectRuntime(id => new(graph[id], null), (_, _, _) => null, _ => 0);
        runtime.RegisterOwner(caster, SceneKnownEnchantState.KnownEmpty);
        void Add(uint id, int duration)
        {
            var root = new CandidateCombatEffectApplication(id, caster, caster, 1, 1, duration)
                { SpellSource = f.Profile.Definition with { Damage = f.Profile.Definition.Damage with { Attribute = 2 } } };
            Require(f.World.TryCommitCombatEffectState(runtime.PrepareBatch([root], f.World.Snapshot().Elapsed)),
                "Shared periodic source grant failed: " + string.Join(';', f.World.ReadCombatEffectFaults().Select(v => v.Reason)));
        }
        Add(900044, 50); Add(900045, 10);
        var before = f.World.Snapshot().Actors.Single(a => a.ActorId == caster.ActorId).CurrentHp;
        var frame = f.World.ReadPlayerAttributes(f.Player)!;
        Require(frame.Modifiers.Element(CombatAttributeRole.SkillCriticalRate, 2) == 100
            && frame.Modifiers.Element(CombatAttributeRole.SkillCriticalDamage, 2) == 50,
            "Live2142 did not publish into the common modifier snapshot.");
        int expected = Math.Max(0, CombatDamageMath.Round(10f * Math.Clamp(frame.Core!.CriticalDamagePercent!.Value + 50, 100, 300) / 100f));
        busy = true; f.Clock.Advance(TimeSpan.FromSeconds(1)); _ = f.World.Snapshot();
        var calls = random.Calls;
        Require(f.World.Snapshot().Actors.Single(a => a.ActorId == caster.ActorId).CurrentHp == before,
            "A failed periodic persistence published the common damage result.");
        busy = false; var committed = f.World.Snapshot().Actors.Single(a => a.ActorId == caster.ActorId).CurrentHp;
        Require(committed == before - expected && random.Calls == calls,
            "Public2142 critical result was omitted, doubled or rerolled after the persistence failure.");
        Require(f.World.TryCommitCombatEffectState(runtime.PrepareRemoval(caster, [900044])), "Critical Buff removal failed.");
        Require(f.World.ReadPlayerAttributes(f.Player)!.Modifiers.Element(CombatAttributeRole.SkillCriticalRate, 2) == 0,
            "Critical Buff removal retained its public channel.");
        var baseline = f.World.ReadPlayerAttributes(f.Player)!.Core!;
        var baselineTick = CandidatePeriodicHealthMath.Resolve(new(1, 900045, 10, -100, -100, 1,
            f.Profile.Definition with { Damage = f.Profile.Definition.Damage with { Attribute = 2 } }),
            baseline.Critical!.Value, checked((short)baseline.Level), checked((short)baseline.Level), baseline.CriticalDamagePercent!.Value,
            100, f.Profile.Definition.Damage.CriticalRateRevision, 0, 0, new PeriodicRandom());
        Add(900044, 10); Add(900045, 10);
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        var afterExpiry = f.World.Snapshot().Actors.Single(a => a.ActorId == caster.ActorId).CurrentHp;
        Require(afterExpiry == committed + baselineTick.SignedChange
            && f.World.ReadPlayerAttributes(f.Player)!.Modifiers.Element(CombatAttributeRole.SkillCriticalRate, 2) == 0,
            "A simultaneous source expiry rejected the final tick or consumed a stale critical channel.");
        Console.WriteLine("Live2142 common periodic critical, frozen SQLite retry, source removal and simultaneous expiry PASS.");
    }

    private sealed class PeriodicRandom : ICandidateOrdinaryMeleeRandom
    {
        public int Calls { get; private set; }
        public int Next(int bound) { Calls++; return bound == 10000 ? 9999 : 0; }
    }
    private sealed class ConstantRandom : ICandidateOrdinaryMeleeRandom
    { public int Next(int bound) => 0; }
}
