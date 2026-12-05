using System.Collections.ObjectModel;
using System.Globalization;

namespace Impact.Server.Domain;

// Shared identities for equipment, passive and lifecycle-owned contributions.
// Keep elemental, spell-group and periodic stages independent.
public static class CombatModifierAttributeChannels
{
    public const string Evidence = "Impact58 current2050/2142/2217 selectors; qualified V15 element/group candidate stages";
    public static AttributeRule Add { get; } = new(AttributeMerge.Add, Evidence);
    public static string ElementId(CandidateEffectElementField field, byte element) => $"buff.element.{field}.{element}";
    public const string AspectEvidence = "Impact C_Spell original87/native+744 labels11915..11917 Sun/Moon/Star; current2185/2186 descriptions, local signed tenths-percent candidate";
    public static string AspectId(bool received, byte aspect) => $"combat.skill-aspect.{(received ? "received" : "outgoing")}.{aspect}";
    public static string SpellGroupId(ushort group) => $"combat.received-spell-group.{group}";
    public static string SpellGroupCriticalId(ushort group) => $"combat.skill-group-critical.{group}";
    public static string SpellModifierId(int kind, ushort group) => $"combat.spell-modifier.{kind}.{group}";
    public static IReadOnlyList<PlayerAttributeDefinition> Definitions { get; } = Array.AsReadOnly(
        Enum.GetValues<CandidateEffectElementField>().SelectMany(field => Enumerable.Range(0, 7).Select(element =>
            new PlayerAttributeDefinition(ElementId(field, (byte)element), null,
                field == CandidateEffectElementField.ReceivedSpellRate ? AttributeStage.IncomingDamage
                : field is CandidateEffectElementField.CriticalRate or CandidateEffectElementField.CriticalDamage
                    ? AttributeStage.Critical : AttributeStage.OutgoingDamage,
                AttributeUnit.PercentagePoints,
                field == CandidateEffectElementField.AttackAgainstElementRate
                    ? new(TargetAttribute: element) : new(SkillElement: element), true, Evidence,
                NativeKey: field switch
                {
                    CandidateEffectElementField.SelfSpellRate => 1101 + element,
                    CandidateEffectElementField.AttackAgainstElementRate => 1094 + element,
                    CandidateEffectElementField.ReceivedSpellRate => 1262 + element,
                    _ => null
                }, CombatRole: field switch
                {
                    CandidateEffectElementField.SelfSpellRate => CombatAttributeRole.SkillSelfRate,
                    CandidateEffectElementField.AttackAgainstElementRate => CombatAttributeRole.AgainstTargetRate,
                    CandidateEffectElementField.ReceivedSpellRate => CombatAttributeRole.ReceivedSkillRate,
                    CandidateEffectElementField.CriticalRate => CombatAttributeRole.SkillCriticalRate,
                    CandidateEffectElementField.CriticalDamage => CombatAttributeRole.SkillCriticalDamage,
                    _ => throw new InvalidDataException("Unmapped element formula role.")
                }))).Concat(Enumerable.Range(1, 3).SelectMany(aspect => new[] { false, true }.Select(received =>
                new PlayerAttributeDefinition(AspectId(received, (byte)aspect), null,
                    received ? AttributeStage.IncomingDamage : AttributeStage.OutgoingDamage, AttributeUnit.PercentagePoints,
                    new(SkillAspect: (byte)aspect), true, AspectEvidence,
                    CombatRole: received ? CombatAttributeRole.ReceivedSkillAspectRate : CombatAttributeRole.SkillAspectDamageRate))))
            .ToArray());

    internal static PlayerAttributeDefinition? DynamicDefinition(string id)
    {
        const string modifierPrefix = "combat.spell-modifier.";
        if (id.StartsWith(modifierPrefix, StringComparison.Ordinal))
        {
            var parts = id[modifierPrefix.Length..].Split('.');
            if (parts.Length == 2 && int.TryParse(parts[0], out var kind) && kind is 1 or 8 or 9 or 10 or 11 or 12 or 17
                && ushort.TryParse(parts[1], out var modifierGroup) && modifierGroup != 0
                && id == SpellModifierId(kind, modifierGroup))
                return new(id, null, AttributeStage.Limit, AttributeUnit.Flat, new(SkillGroup: modifierGroup), true,
                    "Current skill group selectors; V15 B32690 kinds1/9/10/11/12 additive lifecycle candidate");
            return null;
        }
        const string criticalPrefix = "combat.skill-group-critical.";
        if (id.StartsWith(criticalPrefix, StringComparison.Ordinal)
            && ushort.TryParse(id.AsSpan(criticalPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var criticalGroup)
            && criticalGroup != 0 && id == SpellGroupCriticalId(criticalGroup))
            return new(id, null, AttributeStage.Critical, AttributeUnit.PercentagePoints, new(SkillGroup: criticalGroup), true,
                "Impact2205 current group selectors; local additive skill critical chance policy", CombatRole: CombatAttributeRole.SkillCriticalRate);
        const string prefix = "combat.received-spell-group.";
        if (!id.StartsWith(prefix, StringComparison.Ordinal)
            || !ushort.TryParse(id.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var group)
            || group == 0 || id != SpellGroupId(group)) return null;
        // Percentage input is signed32 in this family, not a native WORD or float bucket.
        return new(id, null, AttributeStage.IncomingDamage, AttributeUnit.Flat, new(SkillGroup: group), true,
            Evidence + "; V15 B32690 signed32 points, post-defence/pre-element", CombatRole: CombatAttributeRole.ReceivedSpellGroupRate);
    }
}

public sealed class CombatModifierAttributeSnapshot
{
    public float DodgeRateExtra { get; }
    public float RecoveryRateExtra { get; }
    public float DodgeCapExtra { get; }
    public float DodgeOverflowDivisor { get; }
    public int ReceivedPhysicalRate { get; }
    private readonly IReadOnlyDictionary<string, double> modifiers;
    private readonly IReadOnlyDictionary<(CombatAttributeRole Role, int Element), short> elements;
    private readonly IReadOnlyDictionary<ushort, int> groups;
    private readonly IReadOnlyDictionary<(bool Received, byte Aspect), float> aspects;
    private readonly IReadOnlyDictionary<ushort, short> criticalGroups;
    internal CombatModifierAttributeSnapshot(IReadOnlyList<PlayerAttributeTotal> totals)
    {
        var aspectRows = totals.Where(t => t.Definition.CombatRole is CombatAttributeRole.SkillAspectDamageRate or CombatAttributeRole.ReceivedSkillAspectRate).ToArray();
        foreach (var row in aspectRows)
            if (row.Definition.Condition.SkillAspect is not (>= 1 and <= 3)
                || row.Definition.Condition != new AttributeCondition(SkillAspect: row.Definition.Condition.SkillAspect)
                || !double.IsFinite(row.Value)) throw new InvalidDataException("skill-aspect-layout-unqualified/" + row.Definition.Id);
        aspects = aspectRows.ToDictionary(t => (t.Definition.CombatRole == CombatAttributeRole.ReceivedSkillAspectRate,
            t.Definition.Condition.SkillAspect!.Value), t => (float)t.Value);
        DodgeRateExtra = (float)(totals.SingleOrDefault(t => t.Definition.Id == "combat.dodge-rate-extra")?.Value ?? 0);
        RecoveryRateExtra = (float)(totals.SingleOrDefault(t => t.Definition.Id == "combat.recovery-rate-extra")?.Value ?? 0);
        DodgeCapExtra = (float)(totals.SingleOrDefault(t => t.Definition.Id == "combat.dodge-cap-extra")?.Value ?? 0);
        DodgeOverflowDivisor = (float)(totals.SingleOrDefault(t => t.Definition.Id == "combat.dodge-overflow-divisor")?.Value ?? 0);
        ReceivedPhysicalRate = checked((int)(totals.SingleOrDefault(t => t.Definition.Id == "combat.received-physical")?.Value ?? 0));
        modifiers = totals.Where(t => t.Definition.Id.StartsWith("combat.spell-modifier.", StringComparison.Ordinal))
            .ToDictionary(t => t.Definition.Id, t => t.Value);
        criticalGroups = new ReadOnlyDictionary<ushort, short>(totals.Where(t => t.Definition.Id.StartsWith("combat.skill-group-critical.", StringComparison.Ordinal))
            .ToDictionary(t => t.Definition.Condition.SkillGroup!.Value, t => checked((short)t.Value)));
        bool ElementRole(CombatAttributeRole role) => role is CombatAttributeRole.SkillSelfRate or CombatAttributeRole.ReceivedSkillRate
            or CombatAttributeRole.SkillCriticalRate or CombatAttributeRole.SkillCriticalDamage;
        var rows = totals.Where(t => ElementRole(t.Definition.CombatRole)
            && t.Definition.Condition.SkillElement is >= 0 and <= 6
            && t.Definition.Condition == new AttributeCondition(SkillElement: t.Definition.Condition.SkillElement)).ToArray();
        foreach (var row in rows)
            if (row.Definition.Condition is not { SkillElement: >= 0 and <= 6 } c
                || c != new AttributeCondition(SkillElement: c.SkillElement)
                || row.Value != Math.Truncate(row.Value) || row.Value < long.MinValue || row.Value >= (double)long.MaxValue)
                throw new InvalidDataException("element-attribute-layout-unqualified/" + row.Definition.Id);
        elements = new ReadOnlyDictionary<(CombatAttributeRole, int), short>(rows
            .GroupBy(t => (t.Definition.CombatRole, t.Definition.Condition.SkillElement!.Value))
            .ToDictionary(g => g.Key, g => unchecked((short)g.Aggregate(0L, (v, t) => checked(v + (long)t.Value)))));
        groups = new ReadOnlyDictionary<ushort, int>(totals.Where(t => t.Definition.CombatRole == CombatAttributeRole.ReceivedSpellGroupRate)
            .GroupBy(t => t.Definition.Condition.SkillGroup ?? throw new InvalidDataException("spell-group-selector-unavailable"))
            .ToDictionary(g => g.Key, g => checked((int)g.Sum(t => checked((long)t.Value)))));
    }
    public float Aspect(bool received, byte aspect) => aspects.GetValueOrDefault((received, aspect));
    public short Element(CombatAttributeRole role, int element) => element is >= 1 and <= 6 ? elements.GetValueOrDefault((role, element)) : (short)0;
    public int SpellGroup(ushort group) => groups.GetValueOrDefault(group);
    public short SpellGroupCritical(ushort group) => criticalGroups.GetValueOrDefault(group);
    public int SpellModifier(int kind, ushort group) => checked((int)modifiers.GetValueOrDefault(CombatModifierAttributeChannels.SpellModifierId(kind, group)));
}
