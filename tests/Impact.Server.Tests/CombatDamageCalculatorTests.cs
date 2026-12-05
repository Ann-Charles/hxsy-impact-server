using Impact.Server.Domain;

internal static class CombatDamageCalculatorTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    private static readonly CandidatePlayerSkillElementModifiers Baseline = new(false, 20, 0, 0, 300,
        0, 0, 0, false, 25, 0, 0, "Explicit known-empty fixture channels; V15 candidate stage ownership");
    private static readonly CandidatePlayerSkillAttacker Attacker = new(1, 1, 100, 0, 100, 0, 0);
    private static readonly CandidatePlayerMeleeTarget Target = new(1, 1, 0, 0);
    private static readonly CandidatePlayerSkillDamageInputs Spell = new(100, 0, 0, 0, 2, 0, 0, 0, 0)
    { ElementModifiers = Baseline };
    private static readonly AttributeRule Add = new(AttributeMerge.Add, "Explicit additive fixture producer");

    public static Task Run()
    {
        VerifyDistinctSelectorsAndDeadlines();
        VerifyMissingFactsAndFormulaOwnership();
        VerifyDetachedProducerAndReadOnlyConsumers();
        VerifyTemplateClassificationAndRuntimeOverride();
        VerifyConditionalCritical();
        VerifyUnifiedBranches();
        VerifySkillDamageUnits();
        return Task.CompletedTask;
    }

    private static void VerifySkillDamageUnits()
    {
        Require(CombatDamageCalculator.AllocateSkillHits(121, 4, PlayerSkillDamageAllocation.PerImpact)
            .SequenceEqual(new[] { 121, 121, 121, 121 }), "A full impact was divided by the hit count again.");
        Require(CombatDamageCalculator.AllocateSkillHits(485, 4, PlayerSkillDamageAllocation.WholeCastTotal)
            .SequenceEqual(new[] { 121, 121, 121, 122 }), "Animation budget splitting lost its rounding remainder.");
        Require(CombatDamageCalculator.AllocateSkillHits(3, 4, PlayerSkillDamageAllocation.PerImpact)
            .SequenceEqual(new[] { 3, 3, 3, 3 }), "Small full impacts became zero-damage cuts.");
        Require(CombatDamageCalculator.AllocateSkillHits(0, 1, PlayerSkillDamageAllocation.PerImpact)
            .SequenceEqual(new[] { 0 }), "Zero damage acquired a positive impact.");
        foreach (var input in new[] { (-1, 4, PlayerSkillDamageAllocation.PerImpact),
            (1, 0, PlayerSkillDamageAllocation.PerImpact), (1, 4, (PlayerSkillDamageAllocation)99) })
        {
            try { CombatDamageCalculator.AllocateSkillHits(input.Item1, input.Item2, input.Item3); }
            catch (ArgumentOutOfRangeException) { continue; }
            throw new Exception("Invalid damage allocation inputs were accepted.");
        }
    }

    private static void VerifyDistinctSelectorsAndDeadlines()
    {
        // A qualified fixture demonstrates selector mechanics, not promotion
        // of the pending production UI weapon/category fields.
        const uint skillMask = 1u << 13;
        var definitions = new[]
        {
            Definition("fixture.skill-fire", new(SkillElement: 2), CombatAttributeRole.SkillSelfRate),
            Definition("fixture.target-fire", new(TargetAttribute: 2), CombatAttributeRole.AgainstTargetRate),
            Definition("fixture.skill-weapon", new(SkillWeaponMask: skillMask), CombatAttributeRole.SkillSelfRate),
            Definition("fixture.boss", new(TargetCategory: "boss"), CombatAttributeRole.SkillSelfRate),
            Definition("fixture.elite", new(TargetCategory: "elite"), CombatAttributeRole.SkillSelfRate)
        };
        var factory = Factory(definitions);
        var source = new AttributeSource(AttributeSourceKind.Equipment, "fixture-whole-source");
        factory.ReplaceSource(source, definitions.Select((d, i) => factory.Create(source, i, d.Id,
            new[] { 10, 20, 40, 30, 50 }[i], Add, Now.AddSeconds(1), 71)));
        var frame = factory.ReadSnapshot(Now);
        var context = new AttributeCondition(SkillElement: 2, TargetAttribute: 2,
            WeaponType: 9, TargetCategory: "boss", SkillWeaponMask: skillMask);
        Require(Damage(frame, context) == 216, "Fire skill, fire target, skill weapon and boss channels did not select independently.");
        Require(Damage(frame, context with { TargetAttribute = 0 }) == 180, "Target element used the skill element.");
        Require(Damage(frame, context with { SkillElement = 1 }, Spell with { Attribute = 1 }) == 204,
            "Fire target damage incorrectly required a fire skill.");
        Require(Damage(frame, context with { WeaponType = 20, SkillWeaponMask = 1 }) == 168,
            "Equipped weapon was used to infer the skill's weapon family.");
        Require(Damage(frame, context with { SkillWeaponMask = skillMask | 1 }) == 216,
            "A multi-family skill mask required exact equality instead of bit membership.");
        Require(Damage(frame, context with { TargetCategory = "elite" }) == 240, "Boss and elite channels overlapped.");
        Require(Damage(frame, context with { TargetCategory = "ordinary" }) == 180, "Ordinary target acquired boss/elite contributions.");
        var random = new Rolls();
        Expect(() => Resolve(frame, context, Spell, random, Now.AddSeconds(1)), "snapshot-unavailable-or-expired");
        Require(random.Calls == 0, "Expired snapshot consumed RNG.");
        Require(Damage(factory.ReadSnapshot(Now.AddSeconds(1)), context, at: Now.AddSeconds(1)) == 100,
            "Expiry did not switch to the producer's precompiled frame.");
    }

    private static void VerifyMissingFactsAndFormulaOwnership()
    {
        var definition = Definition("fixture.against-fire", new(TargetAttribute: 2), CombatAttributeRole.AgainstTargetRate);
        var factory = Factory([definition]);
        var source = new AttributeSource(AttributeSourceKind.Buff, "missing-fact-source");
        factory.ReplaceSource(source, [factory.Create(source, 2, definition.Id, 25, Add, effectId: 72)]);
        var random = new Rolls();
        Expect(() => Resolve(factory.ReadSnapshot(Now), new(SkillElement: 2), Spell, random, Now),
            "combat-condition-fact-unavailable/fixture.against-fire/missing-fact-source:effect72:slot2");
        Require(random.Calls == 0, "Unknown target fact became zero after drawing damage RNG.");
        definition = definition with { Id = "fixture.formula-pending", Condition = new(), CombatRole = CombatAttributeRole.None };
        factory = Factory([definition]);
        factory.ReplaceSource(source, [factory.Create(source, 0, definition.Id, 20, Add)]);
        Expect(() => Resolve(factory.ReadSnapshot(Now), new(SkillElement: 2), Spell, random, Now), "combat-channel-formula-unavailable");
        Require(random.Calls == 0, "A named/qualified channel acquired an invented formula stage.");
        definition = definition with { Id = "fixture.unknown", Unit = AttributeUnit.Unknown, ConsumerQualified = false };
        factory = Factory([definition]);
        factory.ReplaceSource(source, [factory.Create(source, 0, definition.Id, 0, Add)]);
        Expect(() => Resolve(factory.ReadSnapshot(Now), new(SkillElement: 2), Spell, random, Now), "attribute-consumer-unqualified");
        Require(random.Calls == 0, "An active unknown zero channel was silently discarded.");
    }

    private static void VerifyDetachedProducerAndReadOnlyConsumers()
    {
        var definition = Definition("fixture.rate", new(SkillElement: 2), CombatAttributeRole.SkillSelfRate);
        var factory = Factory([definition]);
        int compiles = 0;
        factory.CompileCombatCore(_ => { compiles++; return PlayerCombatAttributeCore.FromProfile(CharacterInitialProfile.Create(4)); });
        var live = factory.ReadSnapshot(Now);
        var source = new AttributeSource(AttributeSourceKind.Buff, "staged-source");
        var update = new PlayerAttributeSourceUpdate(source, [factory.Create(source, 0, definition.Id, 30, Add)]);
        var staged = factory.PreviewBatch([update], Now);
        Require(ReferenceEquals(live, factory.ReadSnapshot(Now)) && staged.Generation == live.Generation,
            "Detached producer published a live source or changed factory identity.");
        Require(Damage(staged, new(SkillElement: 2)) == 130 && Damage(live, new(SkillElement: 2)) == 100,
            "Staged and committed frames aliased each other.");
        var captured = Resolve(staged, new(SkillElement: 2), Spell, new Rolls(), Now).Inputs!;
        Require(captured.AttributeStamp == new CombatAttributeReadStamp(staged.ActorId, staged.Generation, staged.Revision),
            "Calculated inputs lost their producer version stamp.");
        var repeated = new Rolls();
        Expect(() => Resolve(staged, new(SkillElement: 2), captured, repeated, Now), "combat-source-channels-already-selected");
        Require(repeated.Calls == 0, "The same snapshot contribution was selected twice.");
        int before = compiles;
        for (int i = 0; i < 100; i++) Require(Damage(staged, new(SkillElement: 2)) == 130, "Repeated reads changed damage.");
        Require(compiles == before, "Combat consumer rebuilt the attribute producer.");
        factory.ApplyBatch([update]);
        Require(Damage(factory.ReadSnapshot(Now), new(SkillElement: 2)) == 130, "Committed source did not reach the same formula.");
        factory.ApplyBatch([PlayerAttributeSourceUpdate.Remove(source)]);
        Require(Damage(factory.ReadSnapshot(Now), new(SkillElement: 2)) == 100 && Damage(staged, new(SkillElement: 2)) == 130,
            "Removal left a contribution or mutated the captured frame.");
    }

    private static void VerifyUnifiedBranches()
    {
        var random = new Rolls();
        var player = CombatDamageCalculator.Resolve(new PlayerMeleeDamageRequest(new(1, 54308, 0, 100, 0, 0, 0),
            Target, CandidatePlayerMeleeBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects,
            CandidatePlayerMeleeParameters.V15Defaults), random);
        Require(player.ResolvedDamage == 54308 && random.Calls == 2, "Player ordinary request changed RNG or float stages.");
        random = new Rolls();
        var mob = CombatDamageCalculator.Resolve(new BiologyMeleeDamageRequest(new(1, 100, 0, 100, 0, 0),
            new(1, 1, 0, 0), new(CandidateOrdinaryMeleeBranch.OrdinaryMobToPlayerEmptyCombatEffects,
                CandidateOrdinaryMeleeTargetState.NormalNonAwakenedNonImmune), CandidateOrdinaryMeleeParameters.V15Defaults), random);
        Require(mob.ResolvedDamage == 100 && random.Calls == 2, "Biology request changed the ordinary branch.");
        random = new Rolls();
        var effect = CombatDamageCalculator.Resolve(new EffectDamageRequest(Attacker, Target,
            Spell with { Attribute = 0, ElementModifiers = null },
            CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects,
            CandidatePlayerMeleeParameters.V15Defaults), random);
        Require(effect.HitRoll == -1 && random.Calls == 1, "Effect damage performed a second hit roll.");
        var factory = Factory(BuffAttributeProjection.Definitions);
        var source = new AttributeSource(AttributeSourceKind.Buff, "received-source");
        var unchanged = CombatDamageCalculator.Resolve(new ReceivedMeleeDamageRequest(16777217, new(0, 0, 0),
            CandidateFuryIncomingBranch.OrdinaryMobMeleeToNormalPlayerKnownFuryOnly,
            new(factory.ReadSnapshot(Now), new(SkillElement: 0), Now)), random);
        Require(unchanged.CommittedDamage == 16777217, "An absent received enhancement rounded a large captured integer cut.");
        factory.ReplaceSource(source, [factory.Create(source, 0, "buff.fury.received-mask3", -100, Add),
            factory.Create(source, 1, "buff.fury.received-mask8", 100, Add)]);
        int before = random.Calls;
        var received = CombatDamageCalculator.Resolve(new ReceivedMeleeDamageRequest(100, new(0, 0, 0),
            CandidateFuryIncomingBranch.OrdinaryMobMeleeToNormalPlayerKnownFuryOnly,
            new(factory.ReadSnapshot(Now), new(SkillElement: 0), Now)), random);
        Require(received.CommittedDamage == 25 && received.AppliedPercent == -75 && random.Calls == before,
            "Snapshot incoming channels merged mask8, lost the -75 floor or rerolled minimum damage.");
        Require(CombatDamageCalculator.Split(101, 3).SequenceEqual(new[] { 33, 33, 35 }), "Captured cut remainder changed.");
    }

    private static void VerifyTemplateClassificationAndRuntimeOverride()
    {
        foreach (var category in Enumerable.Range(0, 13))
        {
            var fields = Enumerable.Repeat("", 71).ToArray(); fields[10] = "5";
            var definition = new SceneBiologyDefinition(123, "fixture", null, category.ToString(), fields,
                TemplateCategory: category);
            var classification = SceneBiologyCombatClassification.Create(definition)!;
            Require(classification.IsBoss == (category is 4 or 11) && classification.IsElite == (category is 3 or 10)
                && !(classification.IsBoss && classification.IsElite), "Template boss/elite predicate differs from the qualified V15 candidate.");
            Require(SceneBiologyCombatClassification.Create(definition with { TemplateCategory = null }) is null,
                "Missing category became ordinary.");
        }
        var template = new CurrentBiologyTemplateAttribute(123, 2, false, "000123", 17, "V.11",
            "explicit-fixture-source", "explicit-fixture-resource");
        var placement = new LocalScenePlacement(1, 123, new(0, 0), TargetTemplateAttribute: template);
        Require(placement.AgainstTargetAttribute == 2
            && (placement with { BiologyId = 124 }).AgainstTargetAttribute is null,
            "Template identity or independent target input was ignored.");
        var definitionRate = Definition("fixture.target-rate", new(TargetAttribute: 2), CombatAttributeRole.AgainstTargetRate);
        var factory = Factory([definitionRate]);
        var source = new AttributeSource(AttributeSourceKind.Buff, "template-selector-source");
        factory.ReplaceSource(source, [factory.Create(source, 0, definitionRate.Id, 20, Add)]);
        int WithOverride(ushort code)
        {
            var current = CurrentBiologyAttributeSelection.Resolve(new(code, false, null, true, template.NativeCode));
            return Damage(factory.ReadSnapshot(Now), new(SkillElement: 2, TargetAttribute: placement.AgainstTargetAttribute),
                Spell with { ElementModifiers = Baseline with { TargetMatchesSpellElement = current.Code == 2 } });
        }
        Require(WithOverride(1) == 120 && WithOverride(2) == 90 && WithOverride(ushort.MaxValue) == 90,
            "Live override changed the against-template rate or skipped independent same-element reduction.");
    }

    private static void VerifyConditionalCritical()
    {
        var factory = Factory(BuffAttributeProjection.Definitions);
        var source = new AttributeSource(AttributeSourceKind.Buff, "critical-source");
        factory.ReplaceSource(source,
        [factory.Create(source, 0, BuffAttributeProjection.ElementId(CandidateEffectElementField.CriticalRate, 2), 10, Add),
            factory.Create(source, 1, BuffAttributeProjection.ElementId(CandidateEffectElementField.CriticalDamage, 2), 20, Add)]);
        var result = CombatDamageCalculator.Resolve(new PlayerSkillDamageRequest(Attacker, Target, Spell,
            CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyQualifiedElementEffects,
            CandidatePlayerMeleeParameters.V15Defaults,
            new(factory.ReadSnapshot(Now), new(SkillElement: 2), Now)), new FixedRoll(0));
        Require(result.ResolvedDamage == 120 && result.CriticalThreshold == 1000 && result.CriticalDamageFactor == 120,
            "Compiled critical channels did not reach their independent formula stages.");
        result = CombatDamageCalculator.Resolve(new PlayerSkillDamageRequest(Attacker, Target, Spell with { Attribute = 1 },
            CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyQualifiedElementEffects,
            CandidatePlayerMeleeParameters.V15Defaults,
            new(factory.ReadSnapshot(Now), new(SkillElement: 1), Now)), new FixedRoll(0));
        Require(result.Outcome == CandidateOrdinaryMeleeOutcome.Hit && result.ResolvedDamage == 100,
            "Critical element channels leaked to another skill element or changed strict equality.");
    }

    private static PlayerAttributeDefinition Definition(string id, AttributeCondition conditions, CombatAttributeRole role)
        => new(id, null, AttributeStage.OutgoingDamage, AttributeUnit.PercentagePoints, conditions, true,
            "Explicit fixture mapping to an already evidenced V15 candidate elemental stage", CombatRole: role);
    private static PlayerAttributeFactory Factory(IEnumerable<PlayerAttributeDefinition> definitions)
    {
        var factory = new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions.Concat(definitions));
        factory.CompileCombatCore(_ => PlayerCombatAttributeCore.FromProfile(CharacterInitialProfile.Create(4)));
        return factory;
    }
    private static int Damage(PlayerBattleAttributeSnapshot frame, AttributeCondition context,
        CandidatePlayerSkillDamageInputs? spell = null, DateTimeOffset? at = null)
        => Resolve(frame, context, spell ?? Spell, new Rolls(), at ?? Now).ResolvedDamage;
    private static CandidatePlayerTargetSkillDamageResult Resolve(PlayerBattleAttributeSnapshot frame, AttributeCondition context,
        CandidatePlayerSkillDamageInputs spell, Rolls random, DateTimeOffset at)
        => CombatDamageCalculator.Resolve(new PlayerSkillDamageRequest(Attacker, Target, spell,
            CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyQualifiedElementEffects,
            CandidatePlayerMeleeParameters.V15Defaults, new(frame, context, at)), random);
    private sealed class Rolls : ICandidateOrdinaryMeleeRandom
    {
        public int Calls { get; private set; }
        public int Next(int bound) => Calls++ == 0 ? 0 : bound - 1;
    }
    private sealed class FixedRoll(int value) : ICandidateOrdinaryMeleeRandom { public int Next(int bound) => value; }
    private static void Expect(Action action, string reason)
    {
        try { action(); }
        catch (InvalidDataException error) when (error.Message.Contains(reason, StringComparison.Ordinal)) { return; }
        throw new Exception("Missing explicit diagnostic: " + reason);
    }
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
}
