using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

// In-memory current-data reproduction. No live service or business DB connection.
internal static class ScytheSummonOrderTests
{
    public static Task Run()
    {
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        Verify(resources, false);
        Verify(resources, true);
        return Task.CompletedTask;
    }

    private static void Verify(ClientResourceCatalog resources, bool ownPets)
    {
        var clock = new Clock();
        var services = new PlayerTargetSkillServices(new(resources), new(resources), new(resources), new(resources), new(resources));
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var inventory = new InventorySnapshot([new(1, 32, InventoryContainerKind.Equipment)],
            [new(1, 1, 1, 5, 15382, 1, 100, Field58: 100)]);
        var profile = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources)).Rebuild(
            CharacterInitialProfile.Create(2048) with { Level = 85,
                Provenance = PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance }, inventory).Profile;
        var weapons = new ClientMainWeaponCatalog(resources, new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
        Require(weapons.TryCreate(profile, inventory, out var weapon, out var reason), "Weapon: " + reason);
        var world = new SharedSceneInstance(new("scythe-order-repro"), [], clock, combatRandom: new FixedRandom(),
            collision: new(new(0, 0, 128, 128, 0x40, new byte[128 * 128])));
        world.UseScheduledSnapshots();
        var monsters = new ClientMonsterSkillCatalog(resources);
        var scene = new ZoneSceneDefinition(world, new(), new Dictionary<uint, ZoneScenePresentation>(), 0, 0, [], monsters.GetSceneProfile);
        var core = PlayerCombatAttributeCore.FromProfile(profile);
        var source = Register(1, new(10, 10)); var peer = Register(2, new(30, 30));
        Require(PlayerSkillExecutionAdapter.TryPrepareRuntime(world, source, services, out var runtime, out _)
            && world.RegisterPlayerProfession(source, runtime!, 2048)
            && world.TryPrepareSpellParticipants(new CombatEffectEntity(peer.ActorId, peer.Token), runtime!, out _)
            && world.RegisterPlayerProfession(peer, runtime!, 2048), "Scene participants missing.");
        var owner = new CombatEffectEntity(source.ActorId, source.Token);
        Summon(peer); if (ownPets) Summon(source);
        var biology = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256).GetBiologyDefinition(47941);
        var a = scene.SpawnTemporaryBiology(source, biology, 1).Single();
        Require(world.ObservePlayerMovement(source, new(28, 10))?.Accepted == true, "B spawn movement failed.");
        var b = scene.SpawnTemporaryBiology(source, biology, 1).Single();
        Require(LocalScenePatrolPosition.DistanceSquared(a.Position, b.Position) >= 17.5 * 17.5, "Targets are not separated.");
        Require(world.ObservePlayerMovement(source, new(a.Position.X - 2, a.Position.Y))?.Accepted == true, "Cast geometry failed.");
        Require(world.TryGetBiologyCombatTarget(source, b.ActorId, out var target), "Real B target missing.");
        var targets = scene.CombatProfiles.ToDictionary(pair => pair.Key, pair => pair.Value.Attributes);
        Require(services.Effects.TryQualifyUnmodifiedSpellSource(runtime!.KnownState(owner), out var qualification,
            out reason, world.ReadCombatAttributes(owner)), "Source: " + reason);
        var definition = services.Definitions.Get(52509, 1, out reason);
        Require(definition is { IsActionlessTargetCommand: true }, "Current pure target command was refused: " + reason);
        Require(!CandidateSkillTargetCommands.TrySelect(definition! with { AnimationSelector = 1 }, services.Effects.Programs.Get, out _),
            "An animated root was mistaken for an actionless command.");
        definition = definition! with { RegisteredFormulaSelection = new(52509, 1, definition!.Kind, 1, definition.FormulaKey, qualification!.Formula) };
        Require(ClientPlayerSkillTimingCatalog.TryReadCastGateTenths(definition, out var gate, out reason), "Gate: " + reason);
        Require(services.Timing.TryCreateQualified(weapon!, new byte[32], definition, .5f, .5f,
            new(0, 0, gate, "Current target command reproduction"), out var timing, out reason), "Timing: " + reason);
        Require(PlayerSkillExecutionAdapter.TryAttach(world, source, services, weapon!, qualification!, targets,
            timing! with { ControlQualification = CandidatePlayerSkillControlClassification.Resolve(definition) },
            out var executable, out reason), "Command adapter: " + reason);
        world.SetPlayerSummonTarget(source, a.ActorId);
        world.SetPlayerSummonTarget(peer, a.ActorId);
        var ownIds = world.Snapshot().Actors.Where(actor => actor.BiologyId is >= 38807 and <= 38809
            && actor.OwnerActorId == source.ActorId).Select(actor => actor.ActorId).ToHashSet();
        var commits = 0;
        Require(world.TryBeginPlayerTargetSkill(source, target! with { Actor = target!.Actor with { ActorId = uint.MaxValue } },
            targets[47941], executable!, () => { commits++; return new(true); }, out _) == ScenePlayerTargetSkillError.TargetUnknown
            && commits == 0, "Unknown target was admitted or spent resources.");
        Require(world.TryBeginPlayerTargetSkill(source with { Token = Guid.NewGuid() }, target!, targets[47941], executable!,
            () => { commits++; return new(true); }, out _) == ScenePlayerTargetSkillError.SourceLeaseInvalid && commits == 0,
            "Stale owner was admitted or spent resources.");
        var error = world.TryBeginPlayerTargetSkill(source, target!, targets[47941], executable!,
            () => { commits++; return new(true); }, out var plan);
        if (!ownPets)
        {
            Require(error == ScenePlayerTargetSkillError.ResourceRejected && plan is null && commits == 0,
                "Only another owner's pets incorrectly qualified a command or spent resources.");
            Console.WriteLine("SCYTHE ORDER no-own-pets/other-owner-only explicit rejection PASS.");
            return;
        }
        Require(ownIds.Count == 3 && error is null && commits == 1, "Command not admitted: " + error);
        world.DispatchPlayerTargetSkills();
        var command = world.Snapshot().PlayerSkillEvents!.Where(item => item.Plan.CastId == plan!.CastId).ToArray();
        Require(command.Any(item => item.Kind == SceneOrdinaryCombatEventKind.CutCommitted && item.Plan.Result is null
            && item.HealthChange is null && item.Effects?.WorldActions.Any(action => action.Command is CandidateEffectPetAttackCommand) == true),
            "Command accepted without its committed public world effect.");
        var started = command.Single(item => item.Kind == SceneOrdinaryCombatEventKind.Started);
        var packets = TargetedSkillEventPackets.FromEvent(started).ToArray();
        Require(packets.Any(packet => BitConverter.ToUInt16(packet) == 40994 && packet[12] == 1)
            && packets.Any(packet => BitConverter.ToUInt16(packet) == SkillCooldownPackets.UpdateMessage)
            && packets.All(packet => BitConverter.ToUInt16(packet) is not (16863 or 42606)), "Command Start/action packet contract failed.");
        var rejected = world.TryBeginPlayerTargetSkill(source, target!, targets[47941], executable!,
            () => { commits++; return new(true); }, out _);
        Require(rejected is ScenePlayerTargetSkillError.Cooldown or ScenePlayerTargetSkillError.CastGate && commits == 1,
            "Immediate command repeated despite normal cooldown or spent twice.");
        // Admission itself sets the owner's ordinary selected target to B. Put it
        // back on A; only a committed pet order can keep exact direct attacks on B.
        world.SetPlayerSummonTarget(source, a.ActorId);
        var sequence = world.Snapshot().MonsterSkillEvents?.LastOrDefault()?.Sequence ?? 0;
        var bHp = world.Snapshot().Actors.Single(actor => actor.ActorId == b.ActorId).CurrentHp;
        for (var i = 0; i < 350; i++) Step();
        var direct = world.Snapshot().MonsterSkillEvents!.Where(item => item.Sequence > sequence
            && item.Kind == SceneOrdinaryCombatEventKind.CutCommitted && item.SummonOwner == source
            && item.Action.Definition.TargetMode == 4 && item.Target.ActorId == b.ActorId && item.Amount > 0
            && item.Health?.ActualDamage > 0).Select(item => item.SourceId).ToHashSet();
        Require(ownIds.SetEquals(direct) && world.Snapshot().Actors.Single(actor => actor.ActorId == b.ActorId).CurrentHp < bHp,
            "All three exact pets did not switch direct attacks to B after ordinary selection returned to A; direct=" + string.Join(',', direct));
        Require(world.ReadMapSelectedTarget(source) == a.ActorId && world.Snapshot().Actors.Single(actor => actor.ActorId == a.ActorId).IsAlive,
            "The ordinary selected A did not remain alive throughout command target B proof.");
        Require(world.Snapshot().MonsterSkillEvents.All(item => item.SummonOwner != peer || item.Target.ActorId != b.ActorId
            || item.Action.Definition.TargetMode != 4), "The command affected another owner's pets.");
        Require(TargetedSkillFailurePackets.Refused(52509)[12] == 0, "Failure Start byte was changed.");
        Require(world.ReadPlayerTargetSkillFaults().Count == 0 && world.ReadCombatEffectFaults().Count == 0,
            "Public command scene faulted.");
        Console.WriteLine($"SCYTHE ORDER current52509 A/B=18m direct three-pet target B PASS; command has no fake damage, normal cooldown retained.");

        ScenePlayerLease Register(uint id, ScenePoint position) => world.RegisterPlayer(id, id, position,
            profile.CurrentHp, profile.MaxHp, profile.Level, core.Defensive,
            ScenePlayerCombatAuthority.BufferedRuntimeAttributes(_ => { }, () => { }), core.Offensive, attributeProfile: profile);
        void Summon(ScenePlayerLease lease)
        {
            var entity = new CombatEffectEntity(lease.ActorId, lease.Token);
            var family = new ClientSummonSelectionCatalog(resources).Family(2048)!;
            foreach (var choice in family.Effects.Take(3))
                Require(world.TryCommitCombatEffectState(runtime!.PrepareSummonSelection(entity, family, choice, 0, At())), "Pet selection failed.");
            var batch = runtime!.PrepareBatch([new(52503, entity, entity, 1, 1, 1000)], At());
            Require(batch.Result.Accepted && world.TryCommitCombatEffectState(batch), "Actual three-pet summon failed.");
        }
        TimeSpan At() => TimeSpan.FromTicks(clock.GetTimestamp());
        void Step() { clock.Advance(TimeSpan.FromMilliseconds(100)); world.AdvanceScheduledFrame(); world.DispatchPlayerTargetSkills(); world.DispatchOwnedSummonSkills(); }
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private sealed class FixedRandom : ICandidateOrdinaryMeleeRandom { public int Next(int exclusiveUpperBound) => 0; }
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(TimeSpan duration) => ticks += duration.Ticks;
    }
}
