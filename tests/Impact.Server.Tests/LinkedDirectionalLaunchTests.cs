using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class LinkedDirectionalLaunchTests
{
    public static void Run(ClientResourceCatalog resources)
    {
        foreach (var skill in new ushort[] { 52560, 52992 })
            foreach (var multiple in new[] { false, true })
                foreach (var body in Enumerable.Range(0, 4)) Verify(resources, skill, multiple, body);
    }

    private static void Verify(ClientResourceCatalog resources, ushort skill, bool multiple, int bodyType)
    {
        var services = new PlayerTargetSkillServices(new(resources), new(resources), new(resources), new(resources), new(resources));
        var clock = new Clock();
        var attributes = new CandidatePlayerMeleeTarget(1, 1, 0, 0);
        var template = new CandidateBiologyCombatDefinition(40323, 10, false, 0, false, 0, false,
            "40323", 0, "synthetic", "synthetic", "synthetic", "synthetic", []);
        var combat = new SceneBiologyPlayerCombatProfile(attributes, 0, false, 40323, "synthetic")
            { TemplateAttributes = new(template, 1, 0, 0, 100, 0, 0, 0) };
        var points = new ScenePoint[] { new(14, 10), new(14, 14), new(14, 6), new(16, 10),
            new(25, 10), new(6, 10), new(10, 28), new(40, 10), new(31, 10) };
        var placements = points.Select((p, i) => new LocalScenePlacement((uint)i + 1, 40323, p,
            IsOffensiveTarget: true, InitialMaxHp: 100000, InitialLevel: 1, BodyRadius: .5f,
            TargetTemplateAttribute: services.Effects.BiologyAttributes.Get(40323).Definition)
            { TargetCombatProfile = combat }).ToArray();
        var world = new SharedSceneInstance(new("linked-directional-launch-fixture"), placements, clock,
            combatRandom: new FixedRandom(), collision: new(new(0, 0, 256, 256, 0x40, new byte[256 * 256])));
        var initial = CharacterInitialProfile.Create(4) with { SecondaryClassMask = 131072 };
        Require(PlayerOffensiveCacheSnapshot.TryCreate(initial, out var cache), "Cache missing.");
        var player = world.RegisterPlayer(1, 1, new(10, 10), 351, 351, offensiveCache: cache, attributeProfile: initial);
        var actors = world.Snapshot().Actors.Where(a => a.Kind == SceneActorKind.Biology).OrderBy(a => a.PlacementId).ToArray();
        Require(world.TryGetBiologyCombatTarget(player, actors[0].ActorId, out var target), "Target missing.");
        Require(PlayerSkillExecutionAdapter.TryPrepareRuntime(world, player, services, out var runtime, out _)
            && world.RegisterPlayerProfession(player, runtime!, 131072), "Profession source missing.");
        Require(services.Effects.TryQualifyUnmodifiedSpellSource(SceneKnownEnchantState.KnownEmpty,
            out var qualification, out _), "Source qualification missing.");
        var definition = services.Definitions.Get(skill, 1)!;
        definition = definition with { RegisteredFormulaSelection = new(skill, 1, definition.Kind, 1,
            definition.FormulaKey, qualification!.Formula) };
        var profiles = new Dictionary<uint, CandidatePlayerMeleeTarget> { [40323] = attributes };
        var appearance = new byte[32];
        BinaryPrimitives.WriteUInt64LittleEndian(appearance.AsSpan(24), (ulong)bodyType << 36);
        Require(ClientPlayerSkillTimingCatalog.TryReadCastGateTenths(definition, out var castGate, out _), "Current cast gate missing.");
        Require(new ClientPlayerSkillTimingCatalog(resources).TryCreateQualified(initial, appearance, definition,
                new(1, 1, 100, 0, 100, 0, 0), cache!, .5f, .5f,
                new(0, 0, castGate, "Current body Motion; synthetic qualified combat inputs"), out var timing, out _),
            "Current model timing failed qualification.");
        var profile = timing! with {
            ProfessionRuntime = runtime,
            Area = multiple ? new(definition.AreaShapeExtent, profiles, state => state.IsComplete, "current parent radius fixture") : null,
            BloodEnergySpell = PlayerSkillWhipHook.Read(services.Variables.GetForDefinition(definition)!)
        };
        var weapon = new MainWeaponCombatCapability(new(1, 1, 3, 9, 1, 1, 100),
            new(1, 24, 131072, 1, 100, 100, 0, 10, 10, 100, new(0, 0, 0, 0, 0, 0), [], "synthetic"),
            initial, cache!, new(1, 100, 0, 100, 0, 0, 0), 2194, 100);
        Require(PlayerSkillExecutionAdapter.TryAttach(world, player, services, weapon, qualification, profiles,
            profile, out var executable, out var reason), "Parent adapter failed: " + reason
                + $"; sample={services.Effects.BiologyAttributes.IsCurrentSample}, state={qualification.State.IsComplete}, "
                + $"formula={definition.RegisteredFormulaSelection?.Modifiers == qualification.Formula}, "
                + $"weapon={weapon.CanResolveOutgoingCombat}/{weapon.AttackAttribute}, damage={definition.Damage}");
        Require(PlayerSkillExecutionAdapter.TryAttachLinked(world, player, services, executable!, out executable, out reason),
            "Linked adapter failed: " + reason);
        var child = executable!.LinkedSkill!.Definition.SkillId;
        var costs = 0;
        var impactCosts = 0;
        Require(world.TryBeginPlayerTargetSkill(player, target!, attributes, executable,
            () => { costs++; return new(true); }, out var parent, impactObservationCommit: inputs =>
            { impactCosts++; return new(true, initial with { CurrentHp = inputs.CurrentHp }, executable.Attacker, inputs.SourceCache); }) is null, "Cast failed.");
        var launchOffset = executable.LinkedSkill!.LaunchOffset;
        clock.Advance(launchOffset); world.DispatchPlayerTargetSkills();
        var launched = world.Snapshot().PlayerSkillEvents!;
        var waves = launched.Where(e => e.Kind == SceneOrdinaryCombatEventKind.Started && e.Plan.Profile.Definition.SkillId == child).ToArray();
        Require(waves.Length == (multiple ? 3 : 1) && waves.Select(e => e.At).Distinct().Count() == 1
            && waves.Select(e => e.Plan.CastId).Distinct().Count() == waves.Length
            && waves.All(e => e.Plan.CastId != parent!.CastId),
            "The early action cut did not launch its independent shockwaves together.");
        var firstBody = launched.Where(e => e.Kind == SceneOrdinaryCombatEventKind.CutCommitted && e.Plan.Profile.Definition.SkillId == skill).ToArray();
        Require(firstBody.Length == 0
            && !launched.Any(e => e.Kind == SceneOrdinaryCombatEventKind.CutCommitted && e.Plan.Profile.Definition.SkillId == child),
            "The launch phase dealt body damage before the sweep, or child damage preceded travel.");
        Require(waves.SelectMany(TargetedSkillEventPackets.FromEvent).All(p =>
            BinaryPrimitives.ReadUInt16LittleEndian(p) == MonsterSkillEventPackets.ActionMessage
            && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(40)) == uint.MaxValue),
            "A projectile queued a full actor action or restarted input/cooldown.");
        clock.Advance(TimeSpan.FromMilliseconds(200)); world.DispatchPlayerTargetSkills();
        var early = world.Snapshot().PlayerSkillEvents!.Where(e => e.Kind == SceneOrdinaryCombatEventKind.CutCommitted && e.Plan.Profile.Definition.SkillId == child).ToArray();
        Require(early.Length > 0 && !early.Any(e => e.Plan.TargetActorId == actors[4].ActorId),
            "Near and distant recipients ignored projectile travel.");
        Require(world.ReadCombatAttributes(new(actors[0].ActorId, target!.Incarnation))!.Totals
            .Any(t => t.Definition.Id == "combat.received-dot-damage.0" && t.Value == 6), "Child vulnerability missing at its own impact phase.");
        clock.Advance(executable.HitOffsets[0] - launchOffset - TimeSpan.FromMilliseconds(200)); world.DispatchPlayerTargetSkills();
        clock.Advance(TimeSpan.FromMilliseconds(200)); world.DispatchPlayerTargetSkills();
        var allHits = world.Snapshot().PlayerSkillEvents!.Where(e => e.Kind == SceneOrdinaryCombatEventKind.CutCommitted).ToArray();
        var body = allHits.Where(e => e.Plan.Profile.Definition.SkillId == skill).ToArray();
        var hits = allHits.Where(e => e.Plan.Profile.Definition.SkillId == child).ToArray();
        Require(body.Length > 0 && body.GroupBy(e => e.Plan.TargetActorId).All(g => g.Count() == 1)
            && body.All(e => e.Plan.CastId == parent!.CastId && e.PresentationAmount == e.Plan.Result!.ResolvedDamage
                && e.At > waves[0].At && e.Sequence > waves.Max(w => w.Sequence)),
            "Parent sweep lost its full damage budget, used the launch key, or borrowed child identities.");
        Require(waves.All(e => e.At == launchOffset) && body.All(e => e.At == executable.HitOffsets[0]),
            "Early release and body impact did not follow their distinct current Motion phases.");
        Require(hits.All(e => e.PresentationAmount > 0)
            && hits.Any(e => e.Plan.TargetActorId == actors[4].ActorId)
            && !hits.Any(e => actors.Skip(5).Take(3).Any(a => a.ActorId == e.Plan.TargetActorId))
            && hits.Any(e => e.Plan.TargetActorId == actors[8].ActorId) == (skill == 52992),
            "Projectile paths lost their independent child damage/range/width.");
        Require(hits.GroupBy(e => (e.Plan.CastId, e.Plan.TargetActorId)).All(g => g.Count() == 1), "A wave hit one incarnation twice.");
        Require(costs == 1 && impactCosts == 1 && runtime!.ProfessionResource(new(player.ActorId, player.Token))!.BloodEnergy == 1,
            "Multiple projectiles repeated cast cost or blood energy.");
        Require(world.ReadPlayerTargetSkillFaults().Count == 0, "Projectile execution faulted.");
        world.DispatchPlayerTargetSkills();
        Require(world.Snapshot().PlayerSkillEvents!.Count(e => e.Kind == SceneOrdinaryCombatEventKind.CutCommitted) == allHits.Length,
            "A completed projectile replayed.");
        Console.WriteLine($"Directional launch skill={skill}, body={bodyType}, waves={waves.Length}, bodyCuts={body.Length}, waveCuts={hits.Length}: passed");
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private sealed class FixedRandom : ICandidateOrdinaryMeleeRandom { public int Next(int bound) => 0; }
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(TimeSpan duration) => ticks += duration.Ticks;
    }
}
