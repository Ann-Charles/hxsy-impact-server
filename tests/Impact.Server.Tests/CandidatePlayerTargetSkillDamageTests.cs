using Impact.Server.Domain;

internal static class CandidatePlayerTargetSkillDamageTests
{
    private static readonly CandidatePlayerSkillAttacker Attacker = new(1, 1, 100, 0, 150, 0, 0);
    private static readonly CandidatePlayerMeleeTarget Target = new(1, 1, 0, 0);
    private static readonly CandidatePlayerSkillDamageInputs Spell = new(105, 105, 36, 10, 0, 0, 0, 0, 0);

    public static Task Run()
    {
        var missRandom = new ScriptedRandom((10000, 500));
        var miss = Resolve(Attacker with { FinalHitRatePercent = -50 }, Target with { FinalDodge = 1000 },
            Spell, missRandom);
        Require(miss.Outcome == CandidateOrdinaryMeleeOutcome.Miss && miss.SignedHitThreshold == 500
            && miss.ResolvedDamage == 0 && missRandom.Remaining == 0,
            "The signed hit threshold equality must miss without damage/critical RNG consumption.");

        var low = Resolve(Attacker, Target, Spell, new ScriptedRandom((10000, 0), (100000, 0), (10000, 9999)));
        var high = Resolve(Attacker, Target, Spell, new ScriptedRandom((10000, 0), (100000, 99999), (10000, 9999)));
        Require(low.Outcome == CandidateOrdinaryMeleeOutcome.Hit && MathF.Abs(low.BaseDamage - 142.8f) < .0001f
            && low.NonCriticalDamage == 129 && high.NonCriticalDamage == 157,
            "The spell formula, actual attack input and nonzero inaccuracy endpoints were lost.");
        var otherSpell = Resolve(Attacker, Target, Spell with { AttackOffset = 175, Damage = 175 },
            new ScriptedRandom((10000, 0), (100000, 0), (10000, 9999)));
        Require(otherSpell.NonCriticalDamage == 214 && otherSpell.BaseDamage == 238,
            "Distinct current coefficients collapsed into one fixed damage.");

        var defended = Resolve(Attacker, Target with { ValidLevel = 100, FinalDefence = 99999 }, Spell,
            new ScriptedRandom((10000, 0), (100000, 0), (10000, 9999)));
        Require(defended.DefenceReducePercent == 80 && defended.LevelOffset == -10
            && defended.NonCriticalDamage == 32,
            "Overflow defence, valid level offset and minimum 25% damage factor changed order.");
        var capped = Resolve(Attacker with { FinalCritical = 99999, FinalCriticalDamagePercent = 301 }, Target,
            Spell, new ScriptedRandom((10000, 0), (100000, 0), (10000, 9999)));
        Require(capped.Outcome == CandidateOrdinaryMeleeOutcome.Critical && capped.CriticalDamageFactor == 300
            && capped.NonCriticalDamage == 129 && capped.ResolvedDamage == 387,
            "Critical chance, cap and the positive damage overlay qualification were omitted.");
        var boundary = Resolve(Attacker with { FinalCritical = 100 }, Target, Spell,
            new ScriptedRandom((10000, 0), (100000, 0), (10000, 6452)));
        Require(boundary.CriticalThreshold == 6452 && boundary.Outcome == CandidateOrdinaryMeleeOutcome.Hit,
            "Critical threshold equality must retain an ordinary hit.");

        var minimum = Resolve(Attacker with { FinalMagicDamage = 0 }, Target,
            Spell with { OnceDamage = 0, InaccuracyRate = 0 },
            new ScriptedRandom((10000, 0), (5, 4), (10000, 9999)));
        Require(minimum.MinimumDamageRoll == 4 && minimum.ResolvedDamage == 5,
            "Skill minimum damage must use the native five-value roll before critical.");
        try
        {
            CandidatePlayerTargetSkillDamage.Resolve(Attacker, Target, Spell with { Attribute = 1 },
                CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects,
                CandidatePlayerMeleeParameters.V15Defaults, new ScriptedRandom());
            throw new Exception("An unimplemented elemental effect branch was silently discarded.");
        }
        catch (InvalidOperationException) { }
        var element = new CandidatePlayerSkillElementModifiers(true, 10, 20, 10, 5, 3, 1, 2, true, 50, 0, 0,
            "qualified V15 element ordering fixture");
        Require(CandidatePlayerSkillElementDamage.Apply(100, 4, element) == 73,
            "Weapon match, self rate, separate target-rate cap, fixed values or target reduction order changed.");
        Require(CandidatePlayerSkillElementDamage.Apply(5, 4, element with
        {
            WeaponMatchesSpellElement = false,
            SelfSpellElementRate = 0,
            AttackAgainstTargetElementRate = 0,
            TargetSpellElementRate = 0,
            AttackAgainstTargetElementFixed = 0,
            TargetSpellElementFixed = 0
        }) == 2, "Same-element reduction must round the removed amount separately.");
        Require(CandidatePlayerSkillElementDamage.Apply(100, 0, element) == 106,
            "Physical skills skip spell-element-only stages, but retain attack-against-target-element contributions.");
        var elemental = CandidatePlayerTargetSkillDamage.Resolve(Attacker, Target,
            Spell with { Attribute = 4, ElementModifiers = element with { TargetMatchesSpellElement = false } },
            CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyQualifiedElementEffects,
            CandidatePlayerMeleeParameters.V15Defaults,
            new ScriptedRandom((10000, 0), (100000, 0), (10000, 9999)));
        Require(elemental.NonCriticalDamage == CandidatePlayerSkillElementDamage.Apply(129, 4,
            element with { TargetMatchesSpellElement = false }),
            "Qualified elemental inputs must enter the real damage calculation before critical/minimum handling.");
        VerifyElementCriticalAndComposition();
        VerifyBaseAdditions();
        return Task.CompletedTask;
    }

    private static void VerifyBaseAdditions()
    {
        var modifiers = new CandidatePlayerSkillBaseDamageModifiers(1, null, 10, 7, "V15 pre-inaccuracy fixture");
        var elemental = Spell with { Attribute = 4, AttrPlus = 1, AttrPlusRate = 50,
            BaseDamageModifiers = modifiers,
            ElementModifiers = new(false, 0, 0, 0, 0, 0, 0, 0, false, 0, 0, 0, "known identity element fixture") };
        var result = CandidatePlayerTargetSkillDamage.Resolve(Attacker, Target, elemental,
            CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyQualifiedElementEffects,
            CandidatePlayerMeleeParameters.V15Defaults,
            new ScriptedRandom((10000, 0), (100000, 0), (10000, 9999)));
        Require(MathF.Abs(result.BaseDamage - 209.8f) < .0001f && result.NonCriticalDamage == 189,
            "Attribute, group and element additions must precede inaccuracy and defence.");
        for (ushort selector = 2; selector <= 6; selector++)
        {
            var spell = Spell with { AttrPlus = selector, AttrPlusRate = 25,
                BaseDamageModifiers = new(selector, 200, 0, null, "explicit selected ability fixture") };
            var resolved = Resolve(Attacker, Target, spell,
                new ScriptedRandom((10000, 0), (100000, 0), (10000, 9999)));
            Require(MathF.Abs(resolved.BaseDamage - 192.8f) < .0001f && resolved.NonCriticalDamage == 174,
                "The selected base ability was replaced by the spell's magic damage input.");
        }
        var unsigned = Spell with { AttackOffset = 0, Damage = 0, InaccuracyRate = 0,
            AttrPlus = 1, AttrPlusRate = ushort.MaxValue,
            BaseDamageModifiers = new(1, null, 0, null, "unsigned WORD rate fixture") };
        Require(Resolve(Attacker, Target, unsigned, new ScriptedRandom((10000, 0), (10000, 9999))).BaseDamage == 65535,
            "A high-bit native AttrPlusRate was sign-extended.");
        var selectorZero = unsigned with { AttackOffset = 100, AttrPlus = 0,
            BaseDamageModifiers = new(0, null, -10, null, "zero selector and negative group fixture") };
        Require(Resolve(Attacker, Target, selectorZero, new ScriptedRandom((10000, 0), (10000, 9999))).BaseDamage == 90,
            "Selector0 must skip the percentage, while preserving a signed group addition.");

        var invalid = new[]
        {
            elemental with { BaseDamageModifiers = null },
            elemental with { BaseDamageModifiers = modifiers with { AttributeSelector = 2 } },
            elemental with { BaseDamageModifiers = modifiers with { SelectedBaseAbility = 100 } },
            elemental with { BaseDamageModifiers = modifiers with { SpellGroupFlat = null } },
            elemental with { BaseDamageModifiers = modifiers with { SpellElementFlat = null } },
            Spell with { AttrPlus = 2, AttrPlusRate = 0,
                BaseDamageModifiers = new(2, null, 0, null, "unavailable ability even at zero rate") }
        };
        foreach (var spell in invalid)
        {
            var random = new ScriptedRandom((10000, 0));
            try
            {
                CandidatePlayerTargetSkillDamage.Resolve(Attacker, Target, spell,
                    spell.ElementModifiers is not null ? CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyQualifiedElementEffects
                        : spell.BaseDamageModifiers is not null ? CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyQualifiedBaseDamage
                            : CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects,
                    CandidatePlayerMeleeParameters.V15Defaults, random);
                throw new Exception("An unqualified pre-inaccuracy source was discarded.");
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException) { }
            Require(random.Remaining == 1, "Invalid base additions consumed the hit RNG before validation.");
        }
        var effectRandom = new ScriptedRandom((10000, 0));
        try
        {
            CandidatePlayerTargetSkillDamage.ResolveEffectDamage(Attacker, Target,
                Spell with { BaseDamageModifiers = new(0, null, 0, null, "copied spell-only input fixture") },
                CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyQualifiedBaseDamage,
                CandidatePlayerMeleeParameters.V15Defaults, effectRandom);
            throw new Exception("Null-Spell damage consumed a Spell-only owner stage.");
        }
        catch (InvalidOperationException) { }
        Require(effectRandom.Remaining == 1, "Null-Spell qualification consumed RNG.");
    }

    private static void VerifyElementCriticalAndComposition()
    {
        var baseline = new CandidatePlayerSkillElementModifiers(false, 0, 0, 0, short.MaxValue,
            0, 0, 0, false, 0, 20, 30, "explicit ordinary element critical fixture");
        CandidatePlayerTargetSkillDamageResult Elemental(CandidatePlayerSkillAttacker attacker,
            CandidatePlayerSkillElementModifiers elements, int roll, short attribute = 4) =>
            CandidatePlayerTargetSkillDamage.Resolve(attacker, Target, Spell with { Attribute = attribute, ElementModifiers = elements },
                CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyQualifiedElementEffects,
                CandidatePlayerMeleeParameters.V15Defaults, new ScriptedRandom((10000, 0), (100000, 0), (10000, roll)));
        var critical = Elemental(Attacker, baseline, 1999);
        Require(critical.CriticalThreshold == 2000 && critical.CriticalDamageFactor == 180
            && critical.Outcome == CandidateOrdinaryMeleeOutcome.Critical && critical.ResolvedDamage == 232,
            "Element critical rate and damage must enter the actual threshold and capped factor.");
        Require(Elemental(Attacker, baseline, 2000).Outcome == CandidateOrdinaryMeleeOutcome.Hit
            && Elemental(Attacker, baseline with { SpellElementCriticalRate = -20 }, 0).CriticalThreshold == 0,
            "Element critical equality or negative-rate clamp changed.");
        Require(Elemental(Attacker with { FinalCriticalDamagePercent = 280 }, baseline, 0).CriticalDamageFactor == 300
            && Elemental(Attacker with { FinalCriticalDamagePercent = 79 }, baseline with
            { SpellElementCriticalDamagePercent = 20 }, 0).CriticalDamageFactor == 100,
            "Element critical damage must be added before cap/floor, not after it.");
        var physical = Elemental(Attacker, baseline, 0, 0);
        Require(physical.CriticalThreshold == 0 && physical.CriticalDamageFactor == 150,
            "Physical spells must not consume spell-element critical modifiers.");

        var source = new CandidateEffectElementSnapshot(new Dictionary<(CandidateEffectElementField, byte), short>
        {
            [(CandidateEffectElementField.SelfSpellRate, 4)] = 3,
            [(CandidateEffectElementField.AttackAgainstElementRate, 6)] = 9,
            [(CandidateEffectElementField.AttackAgainstElementRate, 4)] = 2,
            [(CandidateEffectElementField.CriticalRate, 4)] = 5,
            [(CandidateEffectElementField.CriticalRate, 3)] = 99,
            [(CandidateEffectElementField.CriticalDamage, 4)] = 7
        });
        var target = new CandidateEffectElementSnapshot(new Dictionary<(CandidateEffectElementField, byte), short>
        { [(CandidateEffectElementField.ReceivedSpellRate, 4)] = 6 });
        var composed = CandidateCombatEffectElementComposition.Compose(4, 6, baseline, source, target, true,
            "qualified effect contribution fixture");
        Require(composed.SelfSpellElementRate == 3 && composed.AttackAgainstTargetElementRate == 9
            && composed.TargetSpellElementRate == 6 && composed.SpellElementCriticalRate == 25
            && composed.SpellElementCriticalDamagePercent == 37,
            "Composition must distinguish spell element, target element and the correct owner critical contributions.");
        var wrapped = CandidateCombatEffectElementComposition.Compose(4, 6,
            baseline with { SpellElementCriticalRate = short.MaxValue }, source, target, true, "native word fixture");
        Require(wrapped.SpellElementCriticalRate == -32764, "Native signed-word contribution wrap was lost.");
        try
        {
            CandidateCombatEffectElementComposition.Compose(4, 6, baseline, source, target, false, "unknown received minimum");
            throw new Exception("An unqualified received-rate minimum was silently treated as additive.");
        }
        catch (ArgumentException) { }
        var untouchedRandom = new ScriptedRandom((10000, 0), (100000, 0), (10000, 0));
        try
        {
            CandidatePlayerTargetSkillDamage.Resolve(Attacker, Target,
                Spell with { Attribute = 4, ElementModifiers = baseline with { MatchingWeaponBonusPercent = float.NaN } },
                CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyQualifiedElementEffects,
                CandidatePlayerMeleeParameters.V15Defaults, untouchedRandom);
            throw new Exception("Invalid element inputs were admitted into the random damage calculation.");
        }
        catch (ArgumentException) { }
        Require(untouchedRandom.Remaining == 3, "Malformed element input consumed random state before validation.");
    }

    private static CandidatePlayerTargetSkillDamageResult Resolve(CandidatePlayerSkillAttacker attacker,
        CandidatePlayerMeleeTarget target, CandidatePlayerSkillDamageInputs spell, ICandidateOrdinaryMeleeRandom random) =>
        CandidatePlayerTargetSkillDamage.Resolve(attacker, target, spell,
            spell.BaseDamageModifiers is not null ? CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyQualifiedBaseDamage
                : CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects,
            CandidatePlayerMeleeParameters.V15Defaults, random);

    private static void Require(bool accepted, string message)
    {
        if (!accepted) throw new Exception(message);
    }

    private sealed class ScriptedRandom(params (int Bound, int Value)[] steps) : ICandidateOrdinaryMeleeRandom
    {
        private readonly Queue<(int Bound, int Value)> remaining = new(steps);
        public int Remaining => remaining.Count;
        public int Next(int exclusiveMaximum)
        {
            if (remaining.Count == 0) throw new Exception("Unexpected random draw.");
            var step = remaining.Dequeue();
            if (step.Bound != exclusiveMaximum) throw new Exception($"Expected RNG bound {step.Bound}, got {exclusiveMaximum}.");
            return step.Value;
        }
    }
}
