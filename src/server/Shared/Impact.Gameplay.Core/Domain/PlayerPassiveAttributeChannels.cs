using System.Collections.ObjectModel;
using System.Globalization;

namespace Impact.Server.Domain;

// Current Impact macro arguments/tooltip identities, with V15 arithmetic as
// an explicit candidate. Skill metadata is compiled by the same source ledger.
public static class PlayerPassiveAttributeChannels
{
    // Every independently qualified source shares the same Boolean presence
    // rule; numeric effect stacks remain owned by the effect runtime.
    public static AttributeRule PresenceRule { get; } = new(AttributeMerge.Maximum,
        "Current source-owned passive capability successfully qualified by its common consumer");
    public const string Evidence = "Impact .58 canonical C_Enchant/C_Spell selectors and UI keys; V15 candidate passive composition";
    public static IReadOnlyList<PlayerAttributeDefinition> Definitions { get; } = Build();

    private static IReadOnlyList<PlayerAttributeDefinition> Build()
    {
        var rows = new List<PlayerAttributeDefinition>();
        foreach (var (selector, category, key) in new[] { (0, (string?)null, 1078), (1, "elite", 1086), (2, "boss", 1082), (3, "hostile-player", 1090) })
        {
            rows.Add(new($"combat.damage.physical.{selector}", null, AttributeStage.OutgoingDamage,
                AttributeUnit.PercentagePoints, new(TargetCategory: category), true, Evidence,
                CombatRole: CombatAttributeRole.PhysicalDamageRate));
            rows.Add(new($"combat.damage.skill.{selector}", null, AttributeStage.OutgoingDamage,
                AttributeUnit.PercentagePoints, new(TargetCategory: category), true, Evidence, key,
                CombatRole: CombatAttributeRole.SkillDamageRate));
        }
        // Physical0 is present in the current2062 family and common expertise;
        // unlike the six mapped element panel keys, its UI key is not inferred.
        rows.Add(new("combat.against-target-element.0", null, AttributeStage.OutgoingDamage,
            AttributeUnit.PercentagePoints, new(TargetAttribute: 0), true,
            "Current2062 selector0 physical-target descriptions; shared against-target candidate stage",
            CombatRole: CombatAttributeRole.AgainstTargetRate));
        for (int element = 1; element <= 6; element++)
            rows.Add(new($"combat.against-target-element.{element}", null, AttributeStage.OutgoingDamage,
                AttributeUnit.PercentagePoints, new(TargetAttribute: element), true, Evidence, 1094 + element,
                CombatRole: CombatAttributeRole.AgainstTargetRate));
        for (int bit = 0; bit < 21; bit++)
            rows.Add(new(WeaponLevelId(1u << bit), null, AttributeStage.Limit, AttributeUnit.Flat,
                new(SkillWeaponMask: 1u << bit), true, Evidence));
        rows.Add(new("combat.penetration.rating", null, AttributeStage.Limit, AttributeUnit.Flat,
            new(), true, Evidence + "; ordinary biology zero-toughness baseline only", 1112));
        rows.Add(new("combat.attack-clock.from-speed", null, AttributeStage.Limit, AttributeUnit.Flat,
            new(), true, Evidence + "; existing compiled speed/attack-clock owner"));
        rows.Add(new("combat.damage.rate-limit", null, AttributeStage.Limit, AttributeUnit.Flat,
            new(), true, Evidence + "; current Parameter439, V15 OnEnhanceDamage A34BB0"));
        rows.Add(new("combat.against-target-element.rate-limit", null, AttributeStage.Limit, AttributeUnit.Flat,
            new(), true, Evidence + "; current Parameter440, V15 985E60"));
        return rows.AsReadOnly();
    }

    public static string WeaponLevelId(uint mask) => $"skill.weapon-level.{mask}";
    public static string ReplacementId(ushort group) => $"skill.effect-replacement.{group}";
    public static string HitEffectId(ushort group, uint effect) => $"skill.hit-effect.{group}.{effect}";
    public static string EffectDurationId(uint group) => $"effect.duration-addition.{group}";
    public static string GroupLevelId(ushort group) => $"skill.group-level.{group}";

    // A typed selector family, not an arbitrary ID escape hatch. Its registry
    // contains only groups actually submitted by a qualified source.
    internal static PlayerAttributeDefinition? DynamicDefinition(string id)
    {
        const string levelPrefix = "skill.group-level.";
        if (id.StartsWith(levelPrefix, StringComparison.Ordinal))
        {
            if (!ushort.TryParse(id.AsSpan(levelPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var levelGroup)
                || id != GroupLevelId(levelGroup)) return null;
            return new(id, null, AttributeStage.Limit, AttributeUnit.Flat, new(SkillGroup: levelGroup), true,
                "Current2214 skill group/all weapon level addition; explicit local effective level cap150 from current11042");
        }
        const string durationPrefix = "effect.duration-addition.";
        if (id.StartsWith(durationPrefix, StringComparison.Ordinal))
        {
            if (!uint.TryParse(id.AsSpan(durationPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var durationGroup)
                || durationGroup == 0 || id != EffectDurationId(durationGroup)) return null;
            return new(id, null, AttributeStage.Limit, AttributeUnit.Flat, new(), true,
                "Impact current2100 three conflict-group/additive-tenths pairs; local finite lifetime application policy");
        }
        foreach (var markerPrefix in new[] { "skill.initial-cooldown.", "effect.marker.", "passive.root-effect." })
            if (id.StartsWith(markerPrefix, StringComparison.Ordinal)
                && uint.TryParse(id.AsSpan(markerPrefix.Length), out var key)
                && (markerPrefix != "skill.initial-cooldown." ? key > 0 : key <= ushort.MaxValue)
                && id == markerPrefix + key.ToString(CultureInfo.InvariantCulture))
                return new(id, null, AttributeStage.Limit, AttributeUnit.Flat, new(), true,
                    "Impact current generic cooldown/presence metadata, owned by common Runtime");
        const string hitPrefix = "skill.hit-effect.";
        if (id.StartsWith(hitPrefix, StringComparison.Ordinal))
        {
            var parts = id[hitPrefix.Length..].Split('.');
            if (parts.Length != 2 || !ushort.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var hitGroup)
                || hitGroup == 0 || !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var effect)
                || effect == 0 || id != HitEffectId(hitGroup, effect)) return null;
            return new(id, null, AttributeStage.Limit, AttributeUnit.Flat, new(SkillGroup: hitGroup), true,
                Evidence + "; existing qualified2215 group/child/duration hit consumer");
        }
        const string prefix = "skill.effect-replacement.";
        if (!id.StartsWith(prefix, StringComparison.Ordinal)
            || !ushort.TryParse(id.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var group)
            || group == 0 || id != ReplacementId(group)) return null;
        return new(id, null, AttributeStage.Limit, AttributeUnit.Flat, new(), true,
            Evidence + "; V15 ADB0E0 group effect substitution, current original75 group key");
    }
}

public sealed class PlayerSkillAttributeSnapshot
{
    internal PlayerSkillAttributeSnapshot(IReadOnlyList<PlayerAttributeTotal> totals)
    {
        WeaponLevels = new ReadOnlyDictionary<uint, short>(totals
            .Where(t => t.Definition.Id.StartsWith("skill.weapon-level.", StringComparison.Ordinal))
            .ToDictionary(t => t.Definition.Condition.SkillWeaponMask!.Value, t => unchecked((short)(int)t.Value)));
        GroupLevels = new ReadOnlyDictionary<ushort, int>(totals
            .Where(t => t.Definition.Id.StartsWith("skill.group-level.", StringComparison.Ordinal))
            .ToDictionary(t => t.Definition.Condition.SkillGroup!.Value, t => checked((int)t.Value)));
        EffectReplacements = new ReadOnlyDictionary<ushort, uint>(totals
            .Where(t => t.Definition.Id.StartsWith("skill.effect-replacement.", StringComparison.Ordinal))
            .ToDictionary(t => ushort.Parse(t.Definition.Id.AsSpan("skill.effect-replacement.".Length), CultureInfo.InvariantCulture),
                t => checked((uint)t.Value)));
        HitEffects = Array.AsReadOnly(totals.Where(t => t.Definition.Id.StartsWith("skill.hit-effect.", StringComparison.Ordinal))
            .Select(t => new CandidateEffectSpellHitCommand(0, t.Definition.Condition.SkillGroup!.Value,
                uint.Parse(t.Definition.Id.AsSpan(t.Definition.Id.LastIndexOf('.') + 1), CultureInfo.InvariantCulture),
                checked((int)t.Value))).ToArray());
    }

    public IReadOnlyDictionary<uint, short> WeaponLevels { get; }
    public IReadOnlyDictionary<ushort, int> GroupLevels { get; }
    public IReadOnlyDictionary<ushort, uint> EffectReplacements { get; }
    public IReadOnlyList<CandidateEffectSpellHitCommand> HitEffects { get; }
    public short Level(uint weaponMask)
    {
        int value = 0;
        foreach (var (mask, level) in WeaponLevels)
            if ((weaponMask & mask) != 0) value += level;
        return unchecked((short)value);
    }
    public ushort EffectiveLevel(ushort baseLevel, uint weaponMask, ushort group = 0)
    {
        var basis = unchecked((short)(baseLevel + Level(weaponMask)));
        var addition = weaponMask == 0 ? 0 : GroupLevels.GetValueOrDefault((ushort)0)
            + (group == 0 ? 0 : GroupLevels.GetValueOrDefault(group));
        return checked((ushort)Math.Max(1, addition == 0 ? basis : Math.Min(150L, (long)basis + addition)));
    }
}
