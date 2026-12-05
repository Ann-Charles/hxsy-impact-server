using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;

// Current-definition reproduction of an accepted targeted cast with owned pets.
// This entry runs in memory and never connects to a running service or business DB.
internal static class ScythePrimaryDamageReproTests
{
    public static Task Run()
    {
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        foreach (var pets in new[] { false, true }) Verify(resources, pets);
        return Task.CompletedTask;
    }

    private static void Verify(ClientResourceCatalog resources, bool pets)
    {
        var clock = new AutomaticCombatTestData.Clock(useVirtualUtc: true);
        var services = new PlayerTargetSkillServices(new(resources), new(resources), new(resources), new(resources), new(resources));
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var inventory = new InventorySnapshot([new(1, 32, InventoryContainerKind.Equipment)],
            [new(1, 1, 1, 5, 15382, 1, 100, Field58: 100)]);
        var profile = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources)).Rebuild(
            CharacterInitialProfile.Create(2048) with { Level = 85,
                Provenance = PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance }, inventory).Profile;
        var weapons = new ClientMainWeaponCatalog(resources, new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
        Require(weapons.TryCreate(profile, inventory, out var weapon, out var reason), "Scythe weapon: " + reason);
        var world = new SharedSceneInstance(new("scythe-primary-repro"), [], clock, combatRandom: new FixedRandom(),
            collision: new(new(0, 0, 128, 128, 0x40, new byte[128 * 128])));
        world.UseScheduledSnapshots();
        var monsters = new ClientMonsterSkillCatalog(resources);
        var scene = new ZoneSceneDefinition(world, new(), new Dictionary<uint, ZoneScenePresentation>(), 0, 0, [], monsters.GetSceneProfile);
        var core = PlayerCombatAttributeCore.FromProfile(profile);
        var source = world.RegisterPlayer(1, 1, new(10, 10), profile.CurrentHp, profile.MaxHp, profile.Level,
            core.Defensive, ScenePlayerCombatAuthority.BufferedRuntimeAttributes(_ => { }, () => { }), core.Offensive, attributeProfile: profile);
        Require(PlayerSkillExecutionAdapter.TryPrepareRuntime(world, source, services, out var runtime, out _)
            && world.RegisterPlayerProfession(source, runtime!, 2048), "Scythe real scene runtime missing.");
        var owner = new CombatEffectEntity(source.ActorId, source.Token);
        if (pets)
        {
            var family = new ClientSummonSelectionCatalog(resources).Family(2048)!;
            foreach (var choice in family.Effects.Take(3))
                Require(world.TryCommitCombatEffectState(runtime!.PrepareSummonSelection(owner, family, choice, 0, TimeSpan.Zero)),
                    "Actual pet selection failed.");
            var summon = runtime!.PrepareBatch([new(52503, owner, owner, 1, 1, 1000)], TimeSpan.Zero);
            Require(summon.Result.Accepted && world.TryCommitCombatEffectState(summon), "Actual pet summon failed: " + summon.Result.Reason);
        }
        var biology = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256).GetBiologyDefinition(47941);
        var actor = scene.SpawnTemporaryBiology(source, biology, 1).Single();
        Require(world.ObservePlayerMovement(source, new(actor.Position.X - 2, actor.Position.Y))?.Accepted == true,
            "Scythe actual 2m geometry was not installed.");
        if (pets)
        {
            world.SetPlayerSummonTarget(source, actor.ActorId);
            for (var i = 0; i < 80; i++) Step();
        }
        Require(world.TryGetBiologyCombatTarget(source, actor.ActorId, out var target), "Real47941 target unavailable.");
        var victimOwner = new CombatEffectEntity(target!.Actor.ActorId, target.Incarnation);
        var targetProfile = scene.CombatProfiles[47941];
        Require(services.Effects.TryQualifyUnmodifiedSpellSource(runtime!.KnownState(owner), out var qualification,
            out reason, world.ReadCombatAttributes(owner)), "Actual scythe source failed: " + reason);
        var definition = services.Definitions.Get(52507, 77)!;
        definition = definition with { RegisteredFormulaSelection = new(52507, 77, definition.Kind, 77, 77, qualification!.Formula) };
        Require(ClientPlayerSkillTimingCatalog.TryReadCastGateTenths(definition, out var gate, out reason), "Cast gate: " + reason);
        Require(services.Timing.TryCreateQualified(weapon!, new byte[32], definition, .5f, targetProfile.BodyRadius!.Value,
            new(0, 0, gate, "Current52507 actual target/weapon reproduction"), out var timing, out reason), "Timing: " + reason);
        Require(PlayerSkillExecutionAdapter.TryAttach(world, source, services, weapon!, qualification!,
            scene.CombatProfiles.ToDictionary(pair => pair.Key, pair => pair.Value.Attributes),
            timing! with { ControlQualification = CandidatePlayerSkillControlClassification.Resolve(definition) },
            out var executable, out reason), "Production damage adapter: " + reason);
        var targetState = runtime!.KnownState(victimOwner);
        Require(!pets || targetState.Stacks.ContainsKey(51339), "Three actual pets did not install their real guardian taunt before the cast.");
        var targetQualified = services.Effects.TryQualifyOrdinarySpellTarget(targetState, out var targetReason, world.ReadCombatAttributes(victimOwner));
        Console.WriteLine($"Before cast pets={pets}: alive={target.Actor.IsAlive}, level={target.Actor.Level}, "
            + $"position={target.Actor.Position}, attrs={world.ReadCombatAttributes(victimOwner)?.CanCalculateCombat}, "
            + $"qualified={targetQualified}/{targetReason}, "
            + $"roots={string.Join(',', targetState.Stacks.Keys)}");
        Require(targetQualified, "Actual target effect qualification failed: " + targetReason);
        executable = executable! with { Area = new(definition.AreaShapeExtent,
            scene.CombatProfiles.ToDictionary(pair => pair.Key, pair => pair.Value.Attributes),
            state => services.Effects.TryQualifyOrdinarySpellTarget(state, out _), "Current original41 area")
        { ShapeMode = definition.AreaShapeMode, ForwardRange = definition.MaximumRange,
            TargetAttributesQualified = (state, frame) => services.Effects.TryQualifyOrdinarySpellTarget(state, out _, frame),
            TargetAttributesDiagnostic = (state, frame) => services.Effects.TryQualifyOrdinarySpellTarget(state, out var diagnostic, frame) ? null : diagnostic } };
        Console.WriteLine($"Scythe52507: pets={pets}; targetLevel={actor.Level}/{targetProfile.Attributes.Level}; "
            + $"shape={definition.AreaShapeMode}; radius={definition.AreaShapeExtent}; hits={string.Join(',', executable.HitOffsets.Select(value => value.TotalSeconds))}");
        Require(world.TryBeginPlayerTargetSkill(source, target!, targetProfile.Attributes, executable, () => new(true), out var plan) is null,
            "Scythe52507 was not admitted.");
        for (var i = 0; i < 100; i++) Step();
        Console.WriteLine("Events: " + string.Join(';', world.Snapshot().PlayerSkillEvents!.Select(item => $"{item.Kind}/{item.SliceIndex}/{item.Plan.TargetActorId}/{item.PresentationAmount}")));
        var cuts = world.Snapshot().PlayerSkillEvents!.Where(item => item.Plan.CastId == plan!.CastId
            && item.Kind == SceneOrdinaryCombatEventKind.CutCommitted && item.Plan.TargetActorId == actor.ActorId).ToArray();
        Require(cuts.Any(item => item.PresentationAmount > 0 && item.HealthChange?.ActualDamage > 0),
            "Scythe52507 accepted without own positive HP cut; faults=" + string.Join(';', world.ReadPlayerTargetSkillFaults().Select(fault => fault.Reason)));
        Require(world.ReadPlayerTargetSkillFaults().Count == 0, "Scythe52507 faulted: " + string.Join(';', world.ReadPlayerTargetSkillFaults().Select(fault => fault.Reason)));
        Console.WriteLine($"Scythe52507 own primary damage PASS: pets={pets}; cuts={cuts.Length}; actualDamage={cuts.Sum(item => item.HealthChange!.ActualDamage)}.");
        void Step()
        {
            clock.Advance(TimeSpan.FromMilliseconds(100)); world.AdvanceScheduledFrame();
            world.DispatchPlayerTargetSkills(); world.DispatchOwnedSummonSkills();
        }
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private sealed class FixedRandom : ICandidateOrdinaryMeleeRandom { public int Next(int exclusiveUpperBound) => 0; }
}
