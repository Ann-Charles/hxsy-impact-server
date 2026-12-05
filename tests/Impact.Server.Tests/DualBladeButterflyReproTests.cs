using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class DualBladeButterflyReproTests
{
    internal static void Run(ClientResourceCatalog resources)
    {
        var firstCut = Verify(resources, childMiss: false);
        Verify(resources, childMiss: true);
        Verify(resources, childMiss: false, lethalHp: firstCut + 1);
        Verify(resources, childMiss: false, lethalHp: 1, parentLethal: true);
        VerifyMissPackets();
    }

    private static uint Verify(ClientResourceCatalog resources, bool childMiss, uint? lethalHp = null, bool parentLethal = false)
    {
        var services = new PlayerTargetSkillServices(new(resources), new(resources), new(resources), new(resources), new(resources));
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var weaponItem = resources.GetAll("C_Item.ini").Where(row => row.ClientId is > 0 && row.Fields.Length == 69
            && row.Fields[8] == "7" && row.Fields[9] == "9").Select(row => items.GetItem(row.ClientId!.Value))
            .Where(value => value is { RequiredLevel: <= 1, EquipmentSlot: 5, EquipmentGroup: 0 }).OrderBy(value => value!.Id).First()!;
        var inventory = new InventorySnapshot([new(1, 32, InventoryContainerKind.Equipment)],
            [new(1, 1, 1, 5, weaponItem.Id, 1, 100, Field58: 100)]);
        var profile = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources)).Rebuild(
            CharacterInitialProfile.Create(1) with { Level = 60, AdventureRoadNodes = [40],
                Provenance = PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance }, inventory).Profile;
        var weapons = new ClientMainWeaponCatalog(resources, new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
        Require(weapons.TryCreate(profile, inventory, out var weapon, out var reason), "Butterfly actual weapon: " + reason);
        var clock = new AutomaticCombatTestData.Clock(useVirtualUtc: true);
        var random = new FixedRandom();
        var world = new SharedSceneInstance(new("dual-butterfly-source-repro"), [], clock, combatRandom: random,
            collision: new(new(0, 0, 128, 128, 0x40, new byte[128 * 128])));
        world.UseScheduledSnapshots();
        var scene = new ZoneSceneDefinition(world, new(), new Dictionary<uint, ZoneScenePresentation>(), 0, 0, []);
        var core = PlayerCombatAttributeCore.FromProfile(profile);
        var source = world.RegisterPlayer(1, 1, new(10, 10), profile.CurrentHp, profile.MaxHp, profile.Level, core.Defensive,
            ScenePlayerCombatAuthority.BufferedRuntimeAttributes(_ => { }, () => { }), core.Offensive, attributeProfile: profile);
        var biology = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256).GetBiologyDefinition(47941);
        var actor = scene.SpawnTemporaryBiology(source, biology, 1).Single();
        Require(world.ObservePlayerMovement(source, new(actor.Position.X - 2, actor.Position.Y))?.Accepted == true, "Butterfly 2m geometry unavailable.");
        Require(PlayerSkillExecutionAdapter.TryPrepareRuntime(world, source, services, out var runtime, out _)
            && world.RegisterPlayerProfession(source, runtime!, 1), "Butterfly source runtime missing.");
        var caster = new CombatEffectEntity(source.ActorId, source.Token);
        Require(world.ReadCombatAttributes(caster)!.Totals.SelectMany(total => total.Sources)
            .Any(row => row.Source.Kind == AttributeSourceKind.Passive && row.EffectId == 50368), "Real50368 road source missing.");
        var predicate = new SceneKnownEnchantState(true, new Dictionary<uint, ushort> { [50368] = 1 });
        Require(services.Effects.TryQualifyUnmodifiedSpellSource(predicate, out _, out reason, world.ReadCombatAttributes(caster)),
            "The complete real passive source was not qualified: " + reason);
        Require(!services.Effects.TryQualifyUnmodifiedSpellSource(predicate, out _, out _, null),
            "A passive marker without its actual compiled source granted child qualification.");
        var markerFactory = new PlayerAttributeFactory(9, PlayerAttributeMacroFactory.QualifiedDefinitions);
        markerFactory.CompileCombatCore(_ => core);
        var markerSource = new AttributeSource(AttributeSourceKind.Passive, "marker-without-consumed-slots");
        markerFactory.ApplyBatch([new(markerSource, [markerFactory.Create(markerSource, 0, "effect.marker.50368", 1,
            new(AttributeMerge.Maximum, "Negative fixture: a marker alone proves no consumed attribute slot"), effectId: 50368)])]);
        Require(!services.Effects.TryQualifyUnmodifiedSpellSource(predicate, out _, out _, markerFactory.ReadSnapshot(DateTimeOffset.UtcNow)),
            "A marker without matching effect/slot/macro contributions bypassed passive source qualification.");
        Cast(51802);
        Require(runtime!.Snapshot(caster).Any(effect => effect.Definition.EffectId == 51850), "Actual51802 failed to grant breath51850.");
        for (var i = 0; i < 20; i++) Step();
        Require(runtime.Snapshot(caster).All(effect => effect.Definition.EffectId != 51855), "Short51855 must really expire before this butterfly control.");
        if (lethalHp is { } remaining)
        {
            actor = scene.SpawnTemporaryBiology(source, biology, 1).Single();
            Require(world.ObservePlayerMovement(source, new(actor.Position.X - 2, actor.Position.Y))?.Accepted == true,
                "Lethal butterfly exact target geometry unavailable.");
            Require(world.TryDamage(source, actor.ActorId, actor.CurrentHp - remaining, 100).Accepted,
                "Lethal child HP preparation did not commit.");
        }
        Require(world.TryChangePlayerHealth(source, _ => 1, out _), "Butterfly exact HP preparation failed.");
        var before = world.Snapshot().Actors.Single(value => value.ActorId == actor.ActorId).CurrentHp;
        Require(world.TryGetBiologyCombatTarget(source, actor.ActorId, out var exactVictim), "Exact victim incarnation missing.");
        if (lethalHp is null)
        {
            var missing = runtime.PrepareBatch([new(900799, caster, new(actor.ActorId, exactVictim!.Incarnation), 57, 1, 10)],
                TimeSpan.FromSeconds(6));
            Require(!missing.Result.Accepted && missing.Result.Reason == "missing-or-ambiguous-current-effect"
                && missing.Result.WorldActions.Count == 0 && world.Snapshot().Actors.Single(value => value.ActorId == source.ActorId).CurrentHp == 1
                && runtime.Snapshot(caster).Any(effect => effect.Definition.EffectId == 51850), "Unknown root must reject without spending breath or healing.");
            Console.WriteLine("Unknown exact root rejection: " + missing.Result.Reason);
        }
        random.MissChild = childMiss;
        Cast(51807);
        var snapshot = world.Snapshot();
        var parent = snapshot.PlayerSkillEvents!.Where(item => item.Plan.Profile.Definition.SkillId == 51807
            && item.Kind == SceneOrdinaryCombatEventKind.CutCommitted).ToArray();
        Require(parent.Any(item => item.HealthChange?.ActualDamage > 0), "Butterfly lost its own exact primary damage; childMiss=" + childMiss
            + "; faults=" + string.Join(';', world.ReadPlayerTargetSkillFaults().Select(value => value.Reason)));
        if (parentLethal)
        {
            Require(parent.Length == 1 && parent[0].HealthChange!.AfterHp == 0
                && !snapshot.PlayerEffectDamageEvents!.Any(item => item.TargetActorId == actor.ActorId && item.Presentation.EffectId == 51813)
                && parent.SelectMany(item => item.Effects?.Transitions ?? []).All(transition => transition.Change.After is not { Definition.EffectId: 51807 or 51813 })
                && snapshot.Actors.Single(value => value.ActorId == source.ActorId).CurrentHp == 1
                && runtime.Snapshot(caster).Any(effect => effect.Definition.EffectId == 51850)
                && world.ReadPlayerTargetSkillFaults().Count == 0,
                "A parent-lethal cut incorrectly replayed its refused target root/child or spent a graph it did not execute.");
            Console.WriteLine("Dual-blade parent-lethal cut commits once, no dead-target root/child/heal/breath consumption and no fault PASS.");
            return parent[0].HealthChange!.ActualDamage;
        }
        Require(snapshot.Actors.Single(value => value.ActorId == source.ActorId).CurrentHp > 1, "Real51850 butterfly did not heal its exact caster.");
        var children = snapshot.PlayerEffectDamageEvents!.Where(item => item.TargetActorId == actor.ActorId && item.Source == source
            && item.Presentation.EffectId == 51813).ToArray();
        var childActions = parent.SelectMany(item => item.Effects?.WorldActions ?? []).Where(action => action.Caster == caster
                && action.Target.ActorId == actor.ActorId && action.Command is CandidateEffectResolvedHealthChange { EffectId: 51813 })
            .Select(action => (CandidateEffectResolvedHealthChange)action.Command).ToArray();
        Require((snapshot.Actors.SingleOrDefault(value => value.ActorId == actor.ActorId)?.CurrentHp ?? 0) < before && children.Length == 1
            && (childMiss ? childActions.Length == 1 && childActions[0].CommittedAttack?.Outcome == CandidateOrdinaryMeleeOutcome.Miss && children[0].HealthChange.ActualDamage == 0
                : children[0].HealthChange.ActualDamage > 0), "Real51850 linked child result was missing, duplicated or had the wrong exact outcome.");
        var heal = snapshot.PlayerEffectDamageEvents!.Where(item => item.Source == source && item.TargetActorId == source.ActorId
            && item.HealthChange.ActualHealing > 0 && item.Presentation.EffectId == 51103).ToArray();
        Require(heal.Length == 1 && snapshot.Actors.Single(value => value.ActorId == source.ActorId).CurrentHp == 1 + heal[0].HealthChange.ActualHealing,
            "Butterfly parent healing was not committed exactly once.");
        if (childMiss)
        {
            Require(children[0].Presentation.ResolvedOutcome == CandidateOrdinaryMeleeOutcome.Miss,
                "Frozen real child Miss was not retained for native publication.");
            var packet = EffectDamagePackets.CommittedHp(source.ActorId, actor.ActorId, children[0].HealthChange, children[0].Presentation);
            var decoded = MeleeAttributeResultPackets.Parse(packet[2..]);
            Require(decoded.SourceActorId == source.ActorId && decoded.TargetActorId == actor.ActorId && decoded.Field40 == 51813
                && decoded.Flags == 0 && MeleeAttributeResultPackets.IsSingleZeroMiss(decoded), "Real child Miss lost its exact native source/target/key conversion.");
        }
        if (lethalHp is not null)
            Require(children[0].HealthChange.AfterHp == 0 && parent[0].HealthChange!.AfterHp > 0
                && children[0].HealthChange.BeforeHp == parent[0].HealthChange!.AfterHp
                && parent.SelectMany(item => item.Effects?.Transitions ?? [])
                    .All(transition => transition.Change.After is not { Definition.EffectId: 51813 }),
                "Lethal child did not kill an actually surviving parent target or incorrectly applied its target root.");
        Require(runtime.Snapshot(caster).All(effect => effect.Definition.EffectId != 51850), "Butterfly failed to consume its real breath.");
        Require(world.ReadPlayerTargetSkillFaults().Count == 0, "Butterfly faulted: " + string.Join(';', world.ReadPlayerTargetSkillFaults().Select(value => value.Reason)));
        Console.WriteLine($"Dual-blade actual50368 -> 51802/51850 -> 51807 own damage, healing,51813 childMiss={childMiss}, lethal={lethalHp is not null}, consumption; expired51855 and unknown-root rejection PASS.");
        return parent[0].HealthChange!.ActualDamage;

        void Cast(ushort skill)
        {
            Require(world.TryGetBiologyCombatTarget(source, actor.ActorId, out var target), "Actual butterfly target unavailable.");
            var targetProfile = scene.CombatProfiles[47941];
            Require(services.Effects.TryQualifyUnmodifiedSpellSource(runtime!.KnownState(caster), out var qualification,
                out reason, world.ReadCombatAttributes(caster)), "Butterfly source: " + reason);
            var definition = services.Definitions.Get(skill, 57)!;
            definition = definition with { RegisteredFormulaSelection = new(skill, 57, definition.Kind, 57, 57, qualification!.Formula) };
            if (world.ReadCombatAttributes(caster)!.Skills.EffectReplacements.TryGetValue(definition.SharedCooldownKey, out var root))
                definition = definition with { EnchantId = root, EffectIds = [root] };
            Require(ClientPlayerSkillTimingCatalog.TryReadCastGateTenths(definition, out var gate, out reason), "Butterfly cast gate: " + reason);
            Require(services.Timing.TryCreateQualified(weapon!, new byte[32], definition, .5f, targetProfile.BodyRadius!.Value,
                new(0, 0, gate, "Current road source butterfly reproduction"), out var timing, out reason), "Butterfly timing: " + reason);
            Require(PlayerSkillExecutionAdapter.TryAttach(world, source, services, weapon!, qualification!,
                scene.CombatProfiles.ToDictionary(pair => pair.Key, pair => pair.Value.Attributes), timing!, out var executable, out reason), "Butterfly adapter: " + reason);
            var resourceCommits = 0;
            Require(world.TryBeginPlayerTargetSkill(source, target!, targetProfile.Attributes, executable!, () => { resourceCommits++; return new(true); }, out _) is null,
                "Butterfly source cast was not admitted: " + skill);
            for (var i = 0; i < 40; i++)
                Step();
            Require(resourceCommits == 1, "A parent cast committed its impact resource more than once: " + skill);
        }
        void Step() { clock.Advance(TimeSpan.FromMilliseconds(100)); world.AdvanceScheduledFrame(); world.DispatchPlayerTargetSkills(); }
    }
    private static void VerifyMissPackets()
    {
        var zero = new SceneHealthChange(2, 100, 100, 100, 0, 0, 0, null);
        var miss = new CurrentEffectDamagePresentation(51813, 0, 0) { ResolvedOutcome = CandidateOrdinaryMeleeOutcome.Miss };
        var decoded = MeleeAttributeResultPackets.Parse(EffectDamagePackets.CommittedHp(1, 2, zero, miss)[2..]);
        Require(MeleeAttributeResultPackets.IsSingleZeroMiss(decoded) && decoded.Flags == 0, "Current raw zero Miss conversion was lost.");
        Require(!MeleeAttributeResultPackets.IsSingleZeroMiss(decoded with { Flags = 1 })
            && !MeleeAttributeResultPackets.IsSingleZeroMiss(decoded with { RawValues = [-1] })
            && !MeleeAttributeResultPackets.IsSingleZeroMiss(decoded with { RawValues = [] }), "Unknown zero/positive/empty data was promoted to a Miss.");
        Reject(() => EffectDamagePackets.CommittedHp(1, 2, zero, miss with { ResolvedOutcome = null }));
        Reject(() => EffectDamagePackets.CommittedHp(1, 2, zero, miss with { ResolvedOutcome = CandidateOrdinaryMeleeOutcome.Hit }));
        Reject(() => EffectDamagePackets.CommittedHp(1, 2, zero, miss with { Flags = SkillResultPackets.MissPresentation }));
        Console.WriteLine("Frozen zero-Miss native result and raw0/bit0/current-cache classification, generic-zero and wrong raw flag rejection PASS.");
        static void Reject(Action action) { try { action(); } catch (ArgumentException) { return; } throw new InvalidOperationException("Unqualified zero result was accepted."); }
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private sealed class FixedRandom : ICandidateOrdinaryMeleeRandom
    {
        internal bool MissChild { get; set; }
        private int hitDraws;
        public int Next(int bound) => MissChild && bound == 10000 && ++hitDraws >= 3 ? 9999 : 0;
    }
}
