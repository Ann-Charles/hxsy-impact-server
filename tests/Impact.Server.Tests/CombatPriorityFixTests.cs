using Impact.Server.Domain;

// Registered for the next concentrated test run. No database or live server.
internal static class CombatPriorityFixTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    private static readonly CandidatePlayerMeleeTarget Target = new(1, 1, 0, 0);
    private static readonly CandidatePlayerSkillAttacker Attacker = new(1, 1, 100, 0, 100, 0, 0);
    private static readonly CandidatePlayerSkillDamageInputs Physical = new(100, 0, 0, 0, 0, 0, 0, 0, 0);
    private static readonly AttributeSource Buff = new(AttributeSourceKind.Buff, "priority-fixture");

    public static Task Run()
    {
        VerifyTargetSnapshots();
        VerifyBiologySourceAndRecovery();
        VerifyCriticalComposition();
        VerifyBasicPercentageDomain();
        return Task.CompletedTask;
    }

    private static void VerifyTargetSnapshots()
    {
        var target = Biology(2);
        int Melee() => CombatDamageCalculator.Resolve(new PlayerMeleeDamageRequest(new(1, 100, 0, 100, 0, 0, 0),
            Target, CandidatePlayerMeleeBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects,
            CandidatePlayerMeleeParameters.V15Defaults, TargetAttributes: Incoming(target)), new Rolls()).ResolvedDamage;
        Require(Melee() == 100, "Empty target snapshot changed ordinary damage.");
        Put(target, ("combat.received-damage.0", -50), ("combat.received-physical", -20));
        Require(Melee() == 40, "Player melee did not consume the target's general and physical mitigation once each.");
        var physical = Skill(target, Physical);
        var elemental = Skill(target, Physical with { Attribute = 2,
            ElementModifiers = new(false, 0, 0, 0, 0, 0, 0, 0, false, 0, 0, 0, "Fixture baseline") });
        Require(physical.ResolvedDamage == 40 && elemental.ResolvedDamage == 50,
            "Physical reduction leaked into elemental damage or was omitted from skill damage.");
        target.RemoveSource(Buff);
        target.CompileCombatCore(_ => PlayerCombatAttributeCore.FromBiology(1, new(100, 0, 0, 1000, 50, 0, 100, 0)));
        Require(Melee() < 100, "Target defence from the live core was replaced with the stale request baseline.");
        target.CompileCombatCore(_ => PlayerCombatAttributeCore.FromBiology(1, new(100, 0, 0, 1000, 0, 0, 100, 0)));
        Put(target, ("combat.dodge-rate-extra", 95));
        Require(Skill(target, Physical, new Rolls(5000)).Outcome == CandidateOrdinaryMeleeOutcome.Miss,
            "Separate2086 target dodge did not enter the hit threshold.");
        target.RemoveSource(Buff);
        Require(Melee() == 100 && Skill(target, Physical).ResolvedDamage == 100,
            "Removal left target mitigation or dodge contributions active.");
    }

    private static void VerifyBiologySourceAndRecovery()
    {
        var source = Biology(1, attack: 200); var target = Player(2);
        Put(source, (CombatModifierAttributeChannels.ElementId(CandidateEffectElementField.SelfSpellRate, 2), 50));
        var spell = new CandidatePlayerSkillDamageInputs(100, 0, 0, 0, 2, 0, 0, 0, 0);
        var result = CombatDamageCalculator.Resolve(new BiologySkillDamageRequest(Attacker, Target, spell,
            Incoming(target, 2), Outgoing(source, 2)), new Rolls());
        Require(result.ResolvedDamage == 300, "Biology skill ignored compiled attack or rejected its elemental source Buff.");
        var hot = new CandidateEffectPeriodicHealthAction(1, 1, 100, 100, 100, 1, null) { EffectKind = 1 };
        var recovery = CombatDamageCalculator.Resolve(new PeriodicHealthDamageRequest(hot, 1, Outgoing(source)), new Rolls());
        Require(recovery.SignedChange == 100 && !recovery.Critical, "Biology self recovery was rejected or acquired a critical multiplier.");
        source.RemoveSource(Buff);
        Require(CombatDamageCalculator.Resolve(new BiologySkillDamageRequest(Attacker, Target, spell,
            Incoming(target, 2), Outgoing(source, 2)), new Rolls()).ResolvedDamage == 200,
            "Biology elemental source removal retained its damage bonus.");
    }

    private static void VerifyCriticalComposition()
    {
        var source = Player(1, critical: 9999, rawCriticalDamage: 350); var target = Biology(2);
        Put(target, ("combat.received-critical-damage.0", -100));
        var result = CombatDamageCalculator.Resolve(new PlayerSkillDamageRequest(Attacker, Target, Physical,
            CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects,
            CandidatePlayerMeleeParameters.V15Defaults, Outgoing(source), Incoming(target)), new Rolls());
        Require(result.Outcome == CandidateOrdinaryMeleeOutcome.Critical && result.ResolvedDamage == 250,
            "Base critical damage was capped before applying target anti-critical damage.");
        Put(target, ("combat.received-critical-chance.0", -100));
        result = CombatDamageCalculator.Resolve(new PlayerSkillDamageRequest(Attacker, Target, Physical,
            CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects,
            CandidatePlayerMeleeParameters.V15Defaults, Outgoing(source), Incoming(target)), new Rolls());
        Require(result.Outcome == CandidateOrdinaryMeleeOutcome.Hit && result.ResolvedDamage == 100,
            "Target anti-critical chance did not cancel the attacker's capped100 percent chance.");
    }

    private static void VerifyBasicPercentageDomain()
    {
        var points = new StatPointAttributeContribution(0, 0, 0, 0, 0, 0);
        Require(points.Compose(0, 100, -30) == 70 && points.Compose(0, 100, 150) == 250
            && points.Compose(0, 100, -120) == 0 && StatPointAttributeContribution.ComposeDamage(100, -30, 1000) == 77,
            "Basic attribute percentages rejected legitimate debuffs/large bonuses or produced negative values.");
    }

    private static CandidatePlayerTargetSkillDamageResult Skill(PlayerAttributeFactory target,
        CandidatePlayerSkillDamageInputs spell, Rolls? random = null) => CombatDamageCalculator.Resolve(
        new PlayerSkillDamageRequest(Attacker, Target, spell,
            spell.ElementModifiers is null ? CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects
                : CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyQualifiedElementEffects,
            CandidatePlayerMeleeParameters.V15Defaults, TargetAttributes: Incoming(target, spell.Attribute)), random ?? new Rolls());
    private static PlayerAttributeFactory Factory(uint actor) => new(actor,
        PlayerAttributeMacroFactory.QualifiedDefinitions.Concat(BuffAttributeProjection.Definitions));
    private static PlayerAttributeFactory Biology(uint actor, int attack = 100)
    {
        var factory = Factory(actor);
        factory.CompileCombatCore(_ => PlayerCombatAttributeCore.FromBiology(1, new(attack, 0, 0, 1000, 0, 0, 100, 0)));
        return factory;
    }
    private static PlayerAttributeFactory Player(uint actor, uint critical = 0, float rawCriticalDamage = 100)
    {
        var factory = Factory(actor);
        factory.CompileCombatCore(_ => PlayerCombatAttributeCore.FromProfile(CharacterInitialProfile.Create(4)
            with { DerivedField32 = critical, DerivedField36 = 0, DerivedField40 = 0, DerivedField48 = 100 })
            with { MainSkillAttack = 100, MainWeaponType = 0, UncappedCriticalDamagePercent = rawCriticalDamage });
        return factory;
    }
    private static void Put(PlayerAttributeFactory factory, params (string Id, double Value)[] rows)
        => factory.ReplaceSource(Buff, rows.Select((r, slot) => factory.Create(Buff, slot, r.Id, r.Value,
            PlayerAttributeMacroFactory.EquipmentAdd)));
    private static CombatDamageAttributes Incoming(PlayerAttributeFactory factory, short element = 0)
        => new(factory.ReadSnapshot(Now), new(SkillElement: element, SkillGroup: 0, AttackerCategory: "hostile-player"), Now);
    private static CombatDamageAttributes Outgoing(PlayerAttributeFactory factory, short element = 0)
        => new(factory.ReadSnapshot(Now), new(SkillElement: element, SkillGroup: 0, TargetCategory: "ordinary", TargetAttribute: 0, WeaponType: 0), Now);
    private sealed class Rolls(int hitRoll = 0) : ICandidateOrdinaryMeleeRandom
    {
        private int calls;
        public int Next(int bound) => calls++ == 0 ? Math.Min(hitRoll, bound - 1) : 0;
    }
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
}
