using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class PlayerSkillKeepingAreaTests
{
    public static void Run(ClientResourceCatalog resources)
    {
        foreach (var skill in new ushort[] { 52555, 52989 })
            foreach (var empty in new[] { false, true })
                foreach (var release in new[] { false, true }) Verify(resources, skill, empty, release);
    }

    private static void Verify(ClientResourceCatalog resources, ushort skill, bool empty, bool release)
    {
        var services = new PlayerTargetSkillServices(new(resources), new(resources), new(resources), new(resources), new(resources));
        var clock = new Clock();
        var attributes = new CandidatePlayerMeleeTarget(1, 1, 0, 0);
        var template = new CandidateBiologyCombatDefinition(40323, 10, false, 0, false, 0, false,
            "40323", 0, "synthetic", "synthetic", "synthetic", "synthetic", []);
        var combat = new SceneBiologyPlayerCombatProfile(attributes, 0, false, 40323, "synthetic")
            { TemplateAttributes = new(template, 1, 0, 0, 100, 0, 0, 0) };
        var positions = new ScenePoint[] { new(14, 10), new(12, 12), new(40, 10) };
        var placements = positions.Select((p, i) => new LocalScenePlacement((uint)i + 1, 40323, p,
            IsOffensiveTarget: true, InitialMaxHp: empty && i < 2 ? 1u : 100000u,
            InitialLevel: 1, BodyRadius: .5f) { TargetCombatProfile = combat }).ToArray();
        var world = new SharedSceneInstance(new("keeping-area-fixture"), placements, clock,
            combatRandom: new FixedRandom(), collision: new(new(0, 0, 256, 256, 0x40, new byte[256 * 256])));
        var initial = CharacterInitialProfile.Create(4) with { SecondaryClassMask = 131072 };
        Require(PlayerOffensiveCacheSnapshot.TryCreate(initial, out var cache), "Cache missing.");
        var player = world.RegisterPlayer(1, 1, new(10, 10), 351, 351, offensiveCache: cache, attributeProfile: initial);
        var actors = world.Snapshot().Actors.Where(a => a.Kind == SceneActorKind.Biology).OrderBy(a => a.PlacementId).ToArray();
        Require(world.TryGetBiologyCombatTarget(player, actors[0].ActorId, out var target), "Target missing.");
        Require(PlayerSkillExecutionAdapter.TryPrepareRuntime(world, player, services, out var runtime, out _)
            && world.RegisterPlayerProfession(player, runtime!, 131072), "Profession owner missing.");
        Require(services.Effects.TryQualifyUnmodifiedSpellSource(SceneKnownEnchantState.KnownEmpty,
            out var qualification, out _), "Source qualification missing.");
        var definition = services.Definitions.Get(skill, 1)!;
        definition = definition with { RegisteredFormulaSelection = new(skill, 1, definition.Kind, 1,
            definition.FormulaKey, qualification!.Formula) };
        var profile = new ScenePlayerTargetSkillProfile(definition, new(1, 1, 100, 0, 100, 0, 0), cache!,
            [TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(400)], 30, 2, 10, "keeping area fixture")
        {
            EffectKeys = [false, true], KeepingInterval = TimeSpan.FromMilliseconds(600),
            KeepingMaximumDuration = TimeSpan.FromMilliseconds(1800)
        };
        var weapon = new MainWeaponCombatCapability(new(1, 1, 3, 9, 1, 1, 100),
            new(1, 24, 131072, 1, 100, 100, 0, 10, 10, 100, new(0, 0, 0, 0, 0, 0), [], "synthetic"),
            initial, cache!, new(1, 100, 0, 100, 0, 0, 0), 2190, 100);
        Require(PlayerSkillExecutionAdapter.TryAttach(world, player, services, weapon, qualification,
            new Dictionary<uint, CandidatePlayerMeleeTarget> { [40323] = attributes }, profile, out var executable, out var reason),
            "Adapter failed: " + reason);
        var costs = 0;
        var impactCosts = 0;
        Require(world.TryBeginPlayerTargetSkill(player, target!, attributes, executable!,
            () => { costs++; return new(true); }, out var plan, impactObservationCommit: inputs =>
            {
                impactCosts++;
                Require(inputs.Source == player && inputs.Target == new CombatEffectEntity(target!.Actor.ActorId, target.Incarnation),
                    "First-impact resources lost the original admitted target or source.");
                return new(true, initial with { CurrentHp = inputs.CurrentHp }, executable!.Attacker, inputs.SourceCache);
            }) is null, "Cast refused.");
        clock.Advance(TimeSpan.FromMilliseconds(200)); world.DispatchPlayerTargetSkills();
        var events = world.Snapshot().PlayerSkillEvents!;
        var hits = events.Where(e => e.Kind == SceneOrdinaryCombatEventKind.CutCommitted).ToArray();
        Require(hits.Select(h => h.Plan.TargetActorId).Order().SequenceEqual(actors.Take(2).Select(a => a.ActorId).Order()),
            "The same area cut did not hit both in-range victims or hit the distant victim.");
        for (var i = 0; i < 5; i++) { clock.Advance(TimeSpan.FromMilliseconds(200)); world.DispatchPlayerTargetSkills(); }
        if (!empty)
            foreach (var actor in actors.Take(2))
            {
                Require(world.TryGetBiologyCombatTarget(player, actor.ActorId, out var recipient), "Live recipient missing.");
                var owner = new CombatEffectEntity(actor.ActorId, recipient!.Incarnation);
                Require(services.Effects.TryQualifyOrdinarySpellTarget(runtime!.KnownState(owner), out var targetReason,
                    world.ReadCombatAttributes(owner)), "A keeping hit projection rejected the next skill: " + targetReason);
            }
        Require(world.ContinuePlayerSkillKeeping(player, skill, target!.Actor.ActorId),
            "An admitted keeping area stopped when its victims died or the area became empty.");
        world.StopPlayerSkillKeepingForDifferentSkill(player, skill, 0);
        Require(world.ContinuePlayerSkillKeeping(player, skill, 0, out var retainsNativeLoop) && retainsNativeLoop,
            "Losing the selected target cancelled or restarted the ongoing native area loop.");
        events = world.Snapshot().PlayerSkillEvents!;
        Require(!events.Any(e => e.Kind == SceneOrdinaryCombatEventKind.Cancelled), "Keeping cancelled before its deadline.");
        var starts = events.Where(e => e.Kind == SceneOrdinaryCombatEventKind.Started).ToArray();
        Require(starts.Length == 1 && starts[0].Plan.CastId == plan!.CastId, "Keeping restarted its native action.");
        var messages = starts.SelectMany(TargetedSkillEventPackets.FromEvent)
            .Select(p => BinaryPrimitives.ReadUInt16LittleEndian(p)).ToArray();
        Require(messages.Count(id => id == SkillCastPackets.StartMessage) == 1
            && messages.Count(id => id == SkillCastPackets.ActionMessage) == 1, "Keeping re-opened its native cast bar.");
        Require(costs == 1 && impactCosts == 1 && runtime!.ProfessionResource(new(player.ActorId, player.Token))!.BloodEnergy == 1,
            "Keeping duplicated its cost or cast resource.");
        Require(world.ReadPlayerTargetSkillFaults().Count == 0, "Keeping area faulted.");
        if (empty)
        {
            // Let this cycle's first key pass with no victims, then introduce
            // a new incarnation before its second key.
            clock.Advance(TimeSpan.FromMilliseconds(200)); world.DispatchPlayerTargetSkills();
            var birth = world.SpawnTemporaryBiology(player, placements[0] with
                { InitialMaxHp = 100000, DeathCleanupProfile = new(false) }, 1, _ => { }).Single();
            if (release) Require(world.StopPlayerSkillKeeping(player), "Release refused.");
            clock.Advance(TimeSpan.FromMilliseconds(200)); world.DispatchPlayerTargetSkills();
            Require(world.Snapshot().PlayerSkillEvents!.Any(e => e.Kind == SceneOrdinaryCombatEventKind.CutCommitted
                && e.Plan.TargetActorId == birth.ActorId), "A new in-range incarnation did not join the ongoing cast.");
            if (!release) { clock.Advance(TimeSpan.FromMilliseconds(200)); world.DispatchPlayerTargetSkills(); }
        }
        else
        {
            clock.Advance(TimeSpan.FromMilliseconds(200)); world.DispatchPlayerTargetSkills();
            if (release) Require(world.StopPlayerSkillKeeping(player), "Release refused.");
            clock.Advance(TimeSpan.FromMilliseconds(release ? 200 : 400)); world.DispatchPlayerTargetSkills();
        }
        var completed = world.Snapshot().PlayerSkillEvents!.Where(e => e.Kind == SceneOrdinaryCombatEventKind.Completed).ToArray();
        Require(completed.Length == 1 && !world.Snapshot().PlayerSkillEvents!.Any(e => e.Kind == SceneOrdinaryCombatEventKind.Cancelled)
            && TargetedSkillEventPackets.FromEvent(completed[0]).Single()[^1] == 10,
            "Keeping did not close its original native loop exactly once at the deadline.");
        Require(world.ReadPlayerTargetSkillFaults().Count == 0, "Normal keeping completion was reported as a fault.");
        Require(costs == 1 && impactCosts == 1 && runtime!.ProfessionResource(new(player.ActorId, player.Token))!.BloodEnergy == 1,
            "A newly arrived recipient duplicated the original cast resource.");
        Console.WriteLine($"Keeping area skill={skill}, empty={empty}, release={release}, firstVictims={hits.Length}: passed");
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
