namespace Impact.Server.Domain;

// Current Impact argument shapes, shared by passive and timed effect owners.
// No spell/item ID exceptions. Unknown selector shapes remain diagnostics.
public static partial class PlayerExtendedCombatMacros
{
    public static bool Handles(uint kind) => kind is 2111 or 2112 or 2113 or 2203 or 2214 or 2060
        or 2090 or 2094 or 2095 or 2096 or 2097 or 2100 or 2102 or 2105 or 2107 or 2172 or 3028 or 3035 or 3036 or 2902 or 2911 or 2912 or 2921 or 2121 or 2122 or 2031 or 2032 or 2037 or 2144 or 2148 or 2149 or 2305 or 2110;
    public static IReadOnlyList<PlayerAttributeDefinition> Definitions { get; } =
        Array.AsReadOnly(new[]
        {
            new PlayerAttributeDefinition("combat.dodge-cap-extra", null, AttributeStage.Limit, AttributeUnit.PercentagePoints, new(), true, "Current2095 P3; V15 AD6240/985860 additive overflow cap"),
            new PlayerAttributeDefinition("combat.dodge-overflow-divisor", null, AttributeStage.Limit, AttributeUnit.Flat, new(), true, "Current2095 P4; V15 985860 divisor in tenths"),
            new PlayerAttributeDefinition("combat.defence-cap-extra", null, AttributeStage.Limit, AttributeUnit.PercentagePoints, new(), true, "Current2095 P1 defence-cap increase; current shield expert description, local additive overflow policy"),
            new PlayerAttributeDefinition("combat.defence-overflow-divisor", null, AttributeStage.Limit, AttributeUnit.Flat, new(), true, "Current2095 P2 paired defence divisor; local tenths divisor policy matching the existing dodge axis"),
            new PlayerAttributeDefinition("profession.holy-charge-tick-addition", null, AttributeStage.Limit, AttributeUnit.Flat, new(), true, "Current3028 P1 plus half-second holy charge step; local candidate corroborated by expert1/1.5/2-second descriptions"),
            new PlayerAttributeDefinition("conversion.defence.attack", null, AttributeStage.BasePercentage, AttributeUnit.PercentagePoints, new(), true, "Current2090 P1 defence-to-attack descriptions; local fixed-source conversion stage"),
            new PlayerAttributeDefinition("conversion.defence.critical", null, AttributeStage.BasePercentage, AttributeUnit.PercentagePoints, new(), true, "Current2090 P2 defence-to-critical descriptions; local fixed-source conversion stage"),
            new PlayerAttributeDefinition("conversion.defence.speed", null, AttributeStage.BasePercentage, AttributeUnit.PercentagePoints, new(), true, "Current2090 P3 defence-to-speed descriptions; local fixed-source conversion stage"),
            new PlayerAttributeDefinition("conversion.hp.attack", null, AttributeStage.BasePercentage, AttributeUnit.PercentagePoints, new(), true, "Current2094 P1 and41941 text: attack gains1% HP; local frozen maximum-HP conversion, no attack-to-HP feedback"),
            new PlayerAttributeDefinition("combat.threat-flat", null, AttributeStage.Limit, AttributeUnit.Flat, new(), true, "Impact2121 P1 signed integer; V15 AD20A0/AD1B40 flat hate candidate"),
            new PlayerAttributeDefinition("combat.critical-cap-extra", null, AttributeStage.Limit, AttributeUnit.PercentagePoints, new(), true, "Impact2096 signed cap contribution; panel.10.45 key1117", 1117),
            new PlayerAttributeDefinition("combat.damage.rate-limit-addition", null, AttributeStage.Limit, AttributeUnit.PercentagePoints, new(), true, "Current2107 damage-upper-limit text; local percentage-point addition to current Parameter439 outgoing rate cap; panel.10.44 key1116", 1116),
            new PlayerAttributeDefinition("combat.penetration.rate", null, AttributeStage.Limit, AttributeUnit.PercentagePoints, new(), true, "Impact2097 player P1; V15 989570 candidate normal biology toughness consumer; panel.10.39 key1111", 1111),
            new PlayerAttributeDefinition("combat.toughness.rate", null, AttributeStage.Limit, AttributeUnit.PercentagePoints, new(), true, "V15 AD7670 biology P2 float bucket; candidate normal-biology baseline and989570 consumer"),
            new PlayerAttributeDefinition("skill.star-release-duration-rate", null, AttributeStage.Limit, AttributeUnit.PercentagePoints, new(), true, "Impact3035 release-family duration contribution"),
            new PlayerAttributeDefinition("profession.destiny-period-gain", null, AttributeStage.Limit, AttributeUnit.Flat, new(), true, "Impact3036 P1 and definition period own destiny growth"),
            new PlayerAttributeDefinition("reward.drop-rate", null, AttributeStage.Reward, AttributeUnit.PercentagePoints, new(), true, "Impact2902 generic drop contribution; panel.20.17 key1261", 1261),
            new PlayerAttributeDefinition("reward.monster-experience-rate", null, AttributeStage.Reward, AttributeUnit.PercentagePoints, new(), true, "Impact2912 selector1/2 current text candidate; panel.20.16 key1260", 1260),
            new PlayerAttributeDefinition("reward.quest-experience-rate", null, AttributeStage.Reward, AttributeUnit.PercentagePoints, new(), true, "Impact2912 selector1/3 current text candidate"),
            new PlayerAttributeDefinition("reward.experience-rate", null, AttributeStage.Reward, AttributeUnit.PercentagePoints, new(), true, "Impact2911 P1=100 monster experience contribution; panel.20.16 key1260", 1260),
            new PlayerAttributeDefinition("reward.weapon-expert-experience-rate", null, AttributeStage.Reward, AttributeUnit.PercentagePoints, new(), true,
                "Impact2921 selector100/current descriptions: independent monster weapon expertise experience; additive percentage candidate")
        }.Concat(PlayerAttributeMacroFactory.BasicRateIds.Select(id => new PlayerAttributeDefinition(
            id.Replace("basic.rate.", "basic.total-rate.", StringComparison.Ordinal), null, AttributeStage.BasePercentage,
            AttributeUnit.PercentagePoints, new(), true, "Impact2102 six-axis final multiplier, distinct from2085"))).Concat(CreateReceivedDefinitions()).ToArray());

    public static IReadOnlyList<PlayerAttributeContribution> Project(CurrentCombatEffectDefinition effect,
        CurrentCombatEffectMacro macro, AttributeSource source, PlayerAttributeFactory factory,
        DateTimeOffset? expiresAt, uint? mainWeaponMask, bool biologyOwner = false, int? damageRateLimit = null)
    {
        var p = macro.Command?.Parameters;
        if (p is not { Count: 6 } || p.Any(v => v != decimal.Truncate(v) || v is < int.MinValue or > int.MaxValue))
            throw new InvalidDataException("extended-macro-numeric-domain");
        var result = new List<PlayerAttributeContribution>();
        void Add(string id, decimal value) => result.Add(factory.Create(source, macro.SourceSlot, id,
            (double)value, id.StartsWith("effect.marker.", StringComparison.Ordinal)
                ? PlayerPassiveAttributeChannels.PresenceRule
                : id.StartsWith(ElementFloorPrefix, StringComparison.Ordinal)
                ? new(AttributeMerge.Maximum, "Current2105 received rate floor; strongest live source, no stack multiplication")
                : CombatModifierAttributeChannels.Add, expiresAt, effect.EffectId) with { MacroKind = macro.Kind });
        if (macro.Kind is 2105 or 2172)
        {
            ProjectReceived(macro.Kind, p, Add);
            return result.AsReadOnly();
        }
        if (macro.Kind is 2031 or 2032 or 2037 or 2144 or 2148 or 2149)
        {
            bool valid = macro.Kind switch
            {
                2031 => p[0] is >= 0 and <= 100 && p[1] is >= 0 and <= 999 && p.Skip(2).All(v => v == 0),
                2032 => p[0] is >= 0 and <= 100 && p[1] is >= 0 and <= 999
                    && p[2] is 0 or 100 && p[3] is >= 0 and <= 999 && (p[2] != 0 || p[3] == 0)
                    && p[4] is >= 0 and <= 100 && p[5] == 0,
                2037 => p[0] is >= 0 and <= 100 && p[1] is >= 0 and <= 100 && p.Skip(2).All(v => v == 0),
                2144 => p[0] is >= 1 and <= 100 && p[1] > 0 && p[2] > 0 && p[3] is 0 or 1 && p.Skip(4).All(v => v == 0),
                2148 => p[0] is >= 1 and <= 100 && p[1] is >= 1 and <= uint.MaxValue
                    && p[2] is >= 1 and <= int.MaxValue / 100 && p.Skip(3).All(v => v == 0),
                _ => p.Take(4).All(v => v > 0) && p[1] <= 100 && p.Skip(4).All(v => v == 0)
            };
            if (!valid) throw new InvalidDataException("attack-trigger-current-parameters-unmapped");
            Add($"effect.marker.{effect.EffectId}", 1);
        }
        else if (macro.Kind == 2100)
        {
            // Current secret-stone descriptions pair 10/20 with +1/+2 seconds.
            // All three pairs address effect conflict groups, not spell IDs.
            // This is a local additive lifetime policy from the current data.
            for (var pair = 0; pair < 6; pair += 2)
            {
                if (p[pair] == 0 && p[pair + 1] == 0) continue;
                if (p[pair] is <= 0 or > uint.MaxValue)
                    throw new InvalidDataException("effect-duration-conflict-group-unqualified");
                Add(PlayerPassiveAttributeChannels.EffectDurationId((uint)p[pair]), p[pair + 1]);
            }
        }
        else if (macro.Kind == 2090)
        {
            if (biologyOwner || p.Take(3).Any(v => v is < 0 or > 100) || p.Skip(3).Any(v => v != 0))
                throw new InvalidDataException("defence-conversion-player-core-or-three-axis-unqualified");
            foreach (var (id, axis) in new[] { ("attack", 0), ("critical", 1), ("speed", 2) })
                if (p[axis] != 0) Add("conversion.defence." + id, p[axis]);
        }
        else if (macro.Kind == 2094)
        {
            // Current formal relic text identifies P1 as HP-to-attack. The
            // other nonzero axes occur only in development records and have
            // no mapped meaning; their presence must still reject the root.
            if (biologyOwner || p[0] is < 0 or > 100 || p.Skip(1).Any(v => v != 0))
                throw new InvalidDataException("hp-attack-conversion-player-core-or-single-axis-unqualified");
            if (p[0] != 0) Add("conversion.hp.attack", p[0]);
        }
        else if (macro.Kind == 2095)
        {
            if (p.Skip(4).Any(v => v != 0) || p.Take(4).Any(v => v is < 0 or > short.MaxValue)
                || p[0] > 0 && p[1] == 0 || p[2] > 0 && p[3] == 0
                || p[0] == 0 && p[1] != 0 || p[2] == 0 && p[3] != 0)
                throw new InvalidDataException("defence-or-dodge-overflow-axis-or-divisor-unqualified");
            if (p[0] != 0) { Add("combat.defence-cap-extra", p[0]); Add("combat.defence-overflow-divisor", p[1]); }
            if (p[2] != 0) { Add("combat.dodge-cap-extra", p[2]); Add("combat.dodge-overflow-divisor", p[3]); }
        }
        else if (macro.Kind == 3028)
        {
            if (p[0] is < 0 or > short.MaxValue || p.Skip(1).Any(v => v != 0))
                throw new InvalidDataException("holy-charge-tick-addition-domain");
            Add("profession.holy-charge-tick-addition", p[0]);
        }
        else if (macro.Kind == 2097)
        {
            if (p.Take(2).Any(v => v is < short.MinValue or > short.MaxValue) || p.Skip(2).Any(v => v != 0))
                throw new InvalidDataException("penetration-toughness-two-axis-domain");
            // V15 CanExecute selects player P1 versus biology P2; they share
            // a native bucket, not two universally applicable player bonuses.
            Add(biologyOwner ? "combat.toughness.rate" : "combat.penetration.rate", p[biologyOwner ? 1 : 0]);
        }
        else if (macro.Kind == 2107)
        {
            if (p[0] is < 1 or > short.MaxValue || p.Skip(1).Any(v => v != 0) || damageRateLimit is null or < 0)
                throw new InvalidDataException("outgoing-damage-cap-addition-or-current-basis-unavailable");
            Add("combat.damage.rate-limit-addition", p[0]);
            result.Add(factory.Create(source, macro.SourceSlot, "combat.damage.rate-limit", damageRateLimit.Value,
                new(AttributeMerge.Maximum, PlayerPassiveAttributeChannels.Evidence), expiresAt, effect.EffectId)
                with { MacroKind = macro.Kind });
        }
        else if (macro.Kind == 2305)
        {
            if (p[0] is < short.MinValue or > short.MaxValue || p.Skip(1).Any(v => v != 0) || damageRateLimit is null or < 0)
                throw new InvalidDataException("general-skill-damage-single-value-domain");
            Add("combat.damage.skill.0", p[0]);
            result.Add(factory.Create(source, macro.SourceSlot, "combat.damage.rate-limit", damageRateLimit.Value,
                new(AttributeMerge.Maximum, PlayerPassiveAttributeChannels.Evidence), expiresAt, effect.EffectId)
                with { MacroKind = macro.Kind });
        }
        else if (macro.Kind == 2110)
        {
            // Current52618/52619/120223 explicitly describe P3 as total
            // speed; current76356/76611 describe P5 as total defence. The
            // six-axis family matches2085/2102, including all-axis current
            // development records. Keep the original values and reject an
            // out-of-domain axis before composing any contribution.
            if (p.Any(v => v is < -100 or > short.MaxValue))
                throw new InvalidDataException("total-basic-rate-axis-domain");
            for (var axis = 0; axis < 6; axis++)
                if (p[axis] != 0) Add(PlayerAttributeMacroFactory.BasicRateIds[axis]
                    .Replace("basic.rate.", "basic.total-rate.", StringComparison.Ordinal), p[axis]);
        }
        else if (macro.Kind == 2102)
        {
            for (int axis = 0; axis < 6; axis++)
                if (p[axis] != 0) Add(PlayerAttributeMacroFactory.BasicRateIds[axis].Replace("basic.rate.", "basic.total-rate.", StringComparison.Ordinal), p[axis]);
        }
        else if (macro.Kind == 2060)
        {
            if (p[0] is not (0 or 1) || p[1] is < short.MinValue or > short.MaxValue)
                throw new InvalidDataException("initial-cooldown-selector-unmapped");
            if (p[0] == 0)
            {
                if (p.Skip(2).Any(v => v != 0)) throw new InvalidDataException("initial-cooldown-all-extra-groups");
                Add("skill.initial-cooldown.0", p[1]);
            }
            else
            {
                if (p.Skip(2).All(v => v == 0)) throw new InvalidDataException("initial-cooldown-empty-groups");
                foreach (var group in p.Skip(2).Where(v => v != 0))
                {
                    if (group is < 1 or > ushort.MaxValue) throw new InvalidDataException("initial-cooldown-group-domain");
                    Add($"skill.initial-cooldown.{(ushort)group}", p[1]);
                }
            }
        }
        else if (macro.Kind == 2121)
        {
            if (p[0] == 0 || p.Skip(1).Any(v => v != 0))
                throw new InvalidDataException("flat-threat-single-value-domain");
            Add("combat.threat-flat", p[0]);
            // State identity is independent of the numeric command. Conditions
            // keep observing this definition through the public effect ledger.
            Add($"effect.marker.{effect.EffectId}", 1);
        }
        else if (macro.Kind == 2122)
        {
            // Current C_Enchant has30 single-axis2122 rows. Current same-row
            // descriptions identify signed threat percentages (including
            // reductions); reuse the source-owned rate and threat consumer.
            // Official accumulation/rounding remains a local candidate.
            if (p[0] is < -100 or > short.MaxValue || p.Skip(1).Any(v => v != 0))
                throw new InvalidDataException("threat-rate-single-value-domain");
            Add(EquipmentAttributeChannels.ThreatRate, p[0]);
        }
        else if (macro.Kind == 2912)
        {
            if (p[0] is < 1 or > 3 || p[1] is < -100 or > short.MaxValue || p.Skip(2).Any(v => v != 0))
                throw new InvalidDataException("experience-source-rate-selector-unmapped");
            if (p[0] is 1 or 2) Add("reward.monster-experience-rate", p[1]);
            if (p[0] is 1 or 3) Add("reward.quest-experience-rate", p[1]);
        }
        else if (macro.Kind is 2096 or 3035 or 3036 or 2902 or 2911 or 2921)
        {
            var offset = macro.Kind is 2911 or 2921 ? 1 : 0;
            if (macro.Kind is 2911 or 2921 && p[0] != 100 || p.Skip(offset + 1).Any(v => v != 0)
                || p[offset] < (macro.Kind == 2096 ? short.MinValue : 0) || p[offset] > short.MaxValue)
                throw new InvalidDataException("extended-single-value-selector-unmapped");
            Add(macro.Kind switch
            {
                2096 => "combat.critical-cap-extra", 2097 => "combat.penetration.rate",
                3035 => "skill.star-release-duration-rate", 3036 => "profession.destiny-period-gain",
                2902 => "reward.drop-rate", 2921 => "reward.weapon-expert-experience-rate", _ => "reward.experience-rate"
            }, p[offset]);
        }
        else if (macro.Kind == 2214)
        {
            // Current35326 explicitly distinguishes a selected skill's +5
            // levels from all weapon skills +1. Current11042 states a150 cap.
            // Empty selectors mean all weapon skills, not a shield hit count.
            if (p[5] is < 1 or > short.MaxValue || p.Take(5).Any(v => v is < 0 or > ushort.MaxValue))
                throw new InvalidDataException("skill-level-group-or-addition-domain");
            var groups = p.Take(5).Where(v => v != 0).Select(v => (ushort)v).Distinct().ToArray();
            foreach (var group in groups.Length == 0 ? new ushort[] { 0 } : groups)
                Add(PlayerPassiveAttributeChannels.GroupLevelId(group), p[5]);
        }
        else if (macro.Kind == 2203)
        {
            if (p[5] is < short.MinValue or > short.MaxValue) throw new InvalidDataException("skill-duration-word-domain");
            foreach (var group in p.Take(5).Where(v => v != 0))
            {
                if (group is < 1 or > ushort.MaxValue) throw new InvalidDataException("skill-duration-group-domain");
                Add(CombatModifierAttributeChannels.SpellModifierId(8, (ushort)group), p[5]);
            }
        }
        else for (int offset = 0; offset < 6; offset += 2)
        {
            if (p[offset] == 0 && p[offset + 1] == 0) continue;
            int selector = (int)p[offset];
            if (selector == 0 && mainWeaponMask is > 0 and var mask && System.Numerics.BitOperations.IsPow2(mask))
                selector = System.Numerics.BitOperations.TrailingZeroCount(mask) + 1;
            if (selector is < 1 or > 21 || p[offset + 1] is < short.MinValue or > short.MaxValue)
                throw new InvalidDataException("weapon-macro-current-selector-unavailable");
            // Current2112 P2=1/2/3 descriptions are percentage points,
            // independently of2168's tenths-of-percent input.
            Add(PlayerConditionalAttributeChannels.WeaponId(macro.Kind switch
                { 2111 => "damage", 2112 => "critical-chance", _ => "critical-damage" }, selector + 6), p[offset + 1]);
        }
        return result.AsReadOnly();
    }
}
