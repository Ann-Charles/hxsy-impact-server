using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;

internal static class PlayerSkillCasterResourceTests
{
    public static void Run(ClientResourceCatalog resources)
    {
        foreach (var skill in new ushort[] { 52555, 52989 })
            foreach (var hp in new uint[] { 1, 100000 }) Verify(resources, skill, hp);
    }

    private static void Verify(ClientResourceCatalog resources, ushort skill, uint hp)
    {
        var services = new PlayerTargetSkillServices(new(resources), new(resources), new(resources), new(resources), new(resources));
        var clock = new Clock();
        var attributes = new CandidatePlayerMeleeTarget(1, 1, 0, 0);
        var template = new CandidateBiologyCombatDefinition(40323, 10, false, 0, false, 0, false,
            "40323", 0, "synthetic", "synthetic", "synthetic", "synthetic", []);
        var combat = new SceneBiologyPlayerCombatProfile(attributes, 0, false, 40323, "synthetic")
            { TemplateAttributes = new(template, 1, 0, 0, 100, 0, 0, 0) };
        var world = new SharedSceneInstance(new("keeping-caster-resource-fixture"),
            [new(1, 40323, new(14, 10), IsOffensiveTarget: true, InitialMaxHp: hp,
                InitialLevel: 1, BodyRadius: .5f) { TargetCombatProfile = combat }], clock,
                combatRandom: new FixedRandom(), collision: new(new(0, 0, 256, 256, 0x40, new byte[256 * 256])));
        var initial = CharacterInitialProfile.Create(4) with { SecondaryClassMask = 131072 };
        Require(PlayerOffensiveCacheSnapshot.TryCreate(initial, out var cache), "Cache missing.");
        var player = world.RegisterPlayer(1, 1, new(10, 10), 351, 351, offensiveCache: cache, attributeProfile: initial);
        var victim = world.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Biology);
        Require(world.TryGetBiologyCombatTarget(player, victim.ActorId, out var target), "Target missing.");
        Require(world.ReadCombatAttributes(new(victim.ActorId, target!.Incarnation))?.Core?.Biology is not null,
            "Fixture monster lacks its biology attribute core; configure TargetCombatProfile.TemplateAttributes.");
        Require(PlayerSkillExecutionAdapter.TryPrepareRuntime(world, player, services, out var runtime, out _)
            && world.RegisterPlayerProfession(player, runtime!, 131072), "Profession source missing.");
        var source = new CombatEffectEntity(player.ActorId, player.Token);
        Require(services.Effects.TryQualifyUnmodifiedSpellSource(SceneKnownEnchantState.KnownEmpty,
            out var qualification, out _), "Source qualification missing.");
        var definition = services.Definitions.Get(skill, 1)!;
        definition = definition with { RegisteredFormulaSelection = new(skill, 1, definition.Kind, 1, definition.FormulaKey,
            qualification!.Formula) };
        // Synthetic actor/damage timing isolates the real canonical root and
        // production execution adapter. No learned/weapon grant is asserted.
        var profile = new ScenePlayerTargetSkillProfile(definition,
            new(1, 1, 100, 0, 100, 0, 0), cache!,
            [TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(400)], 30, 2, 10, "explicit keeping resource fixture")
        {
            EffectKeys = [false, true], KeepingInterval = TimeSpan.FromMilliseconds(600),
            KeepingMaximumDuration = TimeSpan.FromMilliseconds(1800)
        };
        var weapon = new MainWeaponCombatCapability(new(1, 1, 3, 9, 1, 1, 100),
            new(1, 24, 131072, 1, 100, 100, 0, 10, 10, 100, new(0, 0, 0, 0, 0, 0), [], "synthetic source"),
            initial, cache!, new(1, 100, 0, 100, 0, 0, 0), 2190, 100);
        Require(PlayerSkillExecutionAdapter.TryAttach(world, player, services, weapon, qualification,
            new Dictionary<uint, CandidatePlayerMeleeTarget> { [40323] = attributes }, profile, out var executable, out var reason),
            "Production adapter failed: " + reason);
        // Movement belongs to a separate collision test; keep this repro on
        // admission, early kill, actual root execution and resource publication.
        executable = executable! with { Movement = null };
        var costs = 0;
        ScenePlayerSkillResourceCommit Commit() { costs++; return new(true); }
        Require(world.TryBeginPlayerTargetSkill(player, target!, attributes, executable, Commit, out _) is null,
            "Keeping cast failed.");
        Require(runtime!.ProfessionResource(source)!.BloodEnergy == 1,
            "The canonical self-resource child did not run at cast admission.");
        Require(world.TryBeginPlayerTargetSkill(player, target!, attributes, executable, Commit, out _) == ScenePlayerTargetSkillError.SkillPending
            && costs == 1 && runtime.ProfessionResource(source)!.BloodEnergy == 1,
            "A repeated pending input granted energy or spent resources.");
        clock.Advance(TimeSpan.FromMilliseconds(200)); world.DispatchPlayerTargetSkills();
        Require(runtime.ProfessionResource(source)!.BloodEnergy == 1, "Early damage duplicated or lost the grant.");
        if (hp > 1)
        {
            clock.Advance(TimeSpan.FromMilliseconds(200)); world.DispatchPlayerTargetSkills();
            clock.Advance(TimeSpan.FromMilliseconds(400)); world.DispatchPlayerTargetSkills();
            clock.Advance(TimeSpan.FromMilliseconds(200)); world.DispatchPlayerTargetSkills();
            Require(world.ReadPlayerTargetSkillFaults().Count == 0, "Root/keeping continuation failed.");
            Require(runtime.ProfessionResource(source)!.BloodEnergy == 1 && costs == 1,
                "The hostile root or second keeping cycle repeated the caster grant.");
            Require(runtime.Snapshot(new(target!.Actor.ActorId, target.Incarnation)).Any(i => definition.EffectIds.Contains(i.Definition.EffectId)),
                "Moving the caster resource erased the hostile debuff.");
        }
        clock.Advance(TimeSpan.FromMilliseconds(hp > 1 ? 800 : 1600)); world.DispatchPlayerTargetSkills();
        if (hp > 1)
            Require(world.TryBeginPlayerTargetSkill(player, target!, attributes, executable, Commit, out _) == ScenePlayerTargetSkillError.Cooldown
                && costs == 1 && runtime.ProfessionResource(source)!.BloodEnergy == 1,
                "A cooldown refusal granted caster resources.");
        clock.Advance(TimeSpan.FromSeconds(3)); world.DispatchPlayerTargetSkills();
        if (hp > 1)
        {
            Require(world.TryBeginPlayerTargetSkill(player, target!, attributes, executable, Commit, out _) is null
                && runtime.ProfessionResource(source)!.BloodEnergy == 2 && costs == 2,
                "A new admitted cast failed to produce its own grant.");
        }
        Console.WriteLine($"Canonical keeping resource skill={skill}, targetHp={hp}: passed");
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
