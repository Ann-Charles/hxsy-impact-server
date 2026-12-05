using System.Collections.ObjectModel;

namespace Impact.Server.Domain;

public sealed record PlayerOutgoingConditionalAttributes(float WeaponDamageRate, float CriticalChance, int CriticalDamage);
public sealed record PlayerIncomingConditionalAttributes(short GlobalDamageRate, short CategoryDamageRate,
    float CriticalChance, int CriticalDamage)
{
    // V15 A34BB0: global and attacker-category factors have separate -75
    // floors and multiply before one final float32 round. No minimum reroll.
    public int Apply(int damage)
    {
        if (damage < 0) throw new ArgumentOutOfRangeException(nameof(damage));
        if (GlobalDamageRate == 0 && CategoryDamageRate == 0) return damage;
        float global = (Math.Max(-75, (int)GlobalDamageRate) + 100f) / 100f;
        float category = (Math.Max(-75, (int)CategoryDamageRate) + 100f) / 100f;
        return Math.Max(0, CombatDamageMath.Round((float)damage * (global * category)));
    }
}

// Compile all supported category/weapon selections at publication/expiry.
// Battle selects one immutable row; it never decodes macros or sums sources.
public sealed class PlayerConditionalCombatSnapshot
{
    private static readonly string[] Categories = ["ordinary", "elite", "boss", "hostile-player"];
    private readonly IReadOnlyDictionary<(string Category, int Weapon), PlayerOutgoingConditionalAttributes> outgoing;
    private readonly IReadOnlyDictionary<string, PlayerIncomingConditionalAttributes> incoming;
    private readonly IReadOnlyDictionary<string, PlayerIncomingConditionalAttributes> incomingAttackBasis;
    private readonly IReadOnlyDictionary<string, PlayerIncomingConditionalAttributes> incomingDot;
    private readonly bool needsTargetCategory, needsAttackerCategory, needsWeapon;

    internal PlayerConditionalCombatSnapshot(IReadOnlyList<PlayerAttributeTotal> totals)
    {
        var selected = totals.Where(t => IsRole(t.Definition.CombatRole)).ToArray();
        foreach (var t in selected)
        {
            var d = t.Definition; var c = d.Condition;
            var expected = d.CombatRole is CombatAttributeRole.ReceivedDamageRate or CombatAttributeRole.ReceivedCriticalChance
                or CombatAttributeRole.ReceivedCriticalDamage or CombatAttributeRole.FuryReceivedMask3
                or CombatAttributeRole.ReceivedPeriodicDamageRate or CombatAttributeRole.FuryReceivedMask8
                or CombatAttributeRole.ReceivedDotDamageRate ? AttributeStage.IncomingDamage
                : d.CombatRole == CombatAttributeRole.WeaponDamageRate ? AttributeStage.OutgoingDamage : AttributeStage.Critical;
            if (d.Stage != expected || d.Unit != AttributeUnit.PercentagePoints || !double.IsFinite(t.Value)
                || d.CombatRole is not (CombatAttributeRole.CriticalChance or CombatAttributeRole.ReceivedCriticalChance
                    or CombatAttributeRole.WeaponCriticalChance) && t.Value != Math.Truncate(t.Value)
                || c.SkillElement.HasValue || c.TargetAttribute.HasValue || c.TargetWeaponType.HasValue
                || c.SkillWeaponMask.HasValue || c.SkillGroup.HasValue || c.WeaponSlot is not null
                || c.WeaponType.HasValue && c.WeaponType is < 7 or > 27
                || c.TargetCategory is not null && !Categories.Contains(c.TargetCategory)
                || c.AttackerCategory is not null && !Categories.Contains(c.AttackerCategory))
                throw new InvalidDataException("conditional-attribute-layout-unqualified/" + d.Id);
        }
        needsTargetCategory = selected.Any(t => t.Definition.Condition.TargetCategory is not null);
        needsAttackerCategory = selected.Any(t => t.Definition.Condition.AttackerCategory is not null);
        needsWeapon = selected.Any(t => t.Definition.Condition.WeaponType.HasValue);
        float Sum(CombatAttributeRole role, AttributeCondition context) => selected
            .Where(t => t.Definition.CombatRole == role && t.Definition.Condition.Matches(context))
            .Aggregate(0f, (v, t) => v + NativeValue(t));
        var outRows = new Dictionary<(string, int), PlayerOutgoingConditionalAttributes>();
        var inRows = new Dictionary<string, PlayerIncomingConditionalAttributes>();
        var basisRows = new Dictionary<string, PlayerIncomingConditionalAttributes>();
        var dotRows = new Dictionary<string, PlayerIncomingConditionalAttributes>();
        foreach (string category in Categories)
        {
            foreach (int weapon in needsWeapon ? Enumerable.Range(7, 21).Prepend(0) : [0])
            {
                var context = new AttributeCondition(TargetCategory: category, WeaponType: weapon);
                outRows.Add((category, weapon), new(Sum(CombatAttributeRole.WeaponDamageRate, context),
                    Sum(CombatAttributeRole.CriticalChance, context) + Sum(CombatAttributeRole.WeaponCriticalChance, context),
                    checked((int)Sum(CombatAttributeRole.CriticalDamage, context) + (int)Sum(CombatAttributeRole.WeaponCriticalDamage, context))));
            }
            float Received(bool global) => selected.Where(t => t.Definition.CombatRole is
                    CombatAttributeRole.ReceivedDamageRate or CombatAttributeRole.FuryReceivedMask3)
                .Where(t => global ? t.Definition.Condition.AttackerCategory is null
                    : t.Definition.Condition.AttackerCategory == category)
                .Aggregate(0f, (v, t) => v + (float)t.Value);
            var contextIn = new AttributeCondition(AttackerCategory: category);
            inRows.Add(category, new(unchecked((short)checked((int)Received(true))),
                unchecked((short)checked((int)Received(false))), Sum(CombatAttributeRole.ReceivedCriticalChance, contextIn),
                checked((int)Sum(CombatAttributeRole.ReceivedCriticalDamage, contextIn))));
            float Basis(bool global) => selected.Where(t => t.Definition.CombatRole is
                    CombatAttributeRole.ReceivedPeriodicDamageRate or CombatAttributeRole.FuryReceivedMask8)
                .Where(t => global ? t.Definition.Condition.AttackerCategory is null
                    : t.Definition.Condition.AttackerCategory == category)
                .Aggregate(0f, (v, t) => v + (float)t.Value);
            basisRows.Add(category, new(unchecked((short)checked((int)Basis(true))),
                unchecked((short)checked((int)Basis(false))), 0, 0));
            float Dot(bool global) => selected.Where(t => t.Definition.CombatRole == CombatAttributeRole.ReceivedDotDamageRate)
                .Where(t => global ? t.Definition.Condition.AttackerCategory is null
                    : t.Definition.Condition.AttackerCategory == category)
                .Aggregate(0f, (v, t) => v + (float)t.Value);
            dotRows.Add(category, new(unchecked((short)checked((int)Dot(true))),
                unchecked((short)checked((int)Dot(false))), 0, 0));
        }
        outgoing = new ReadOnlyDictionary<(string, int), PlayerOutgoingConditionalAttributes>(outRows);
        incoming = new ReadOnlyDictionary<string, PlayerIncomingConditionalAttributes>(inRows);
        incomingAttackBasis = new ReadOnlyDictionary<string, PlayerIncomingConditionalAttributes>(basisRows);
        incomingDot = new ReadOnlyDictionary<string, PlayerIncomingConditionalAttributes>(dotRows);
    }

    public PlayerOutgoingConditionalAttributes Outgoing(AttributeCondition context, int? compiledWeaponType = null)
    {
        string category = context.TargetCategory ?? (needsTargetCategory
            ? throw new InvalidDataException("combat-condition-fact-unavailable/target-category") : "ordinary");
        int weapon = context.WeaponType ?? compiledWeaponType ?? (needsWeapon
            ? throw new InvalidDataException("combat-condition-fact-unavailable/weapon-type") : 0);
        if (!needsWeapon) weapon = 0;
        return outgoing.TryGetValue((category, weapon), out var row) ? row
            : throw new InvalidDataException("combat-condition-selector-unmapped/outgoing");
    }
    public PlayerIncomingConditionalAttributes Incoming(AttributeCondition context)
    {
        string category = context.AttackerCategory ?? (needsAttackerCategory
            ? throw new InvalidDataException("combat-condition-fact-unavailable/attacker-category") : "ordinary");
        return incoming.TryGetValue(category, out var row) ? row
            : throw new InvalidDataException("combat-condition-selector-unmapped/incoming");
    }
    internal static bool IsRole(CombatAttributeRole role) => role is CombatAttributeRole.CriticalChance
        or CombatAttributeRole.CriticalDamage or CombatAttributeRole.ReceivedCriticalChance or CombatAttributeRole.ReceivedCriticalDamage
        or CombatAttributeRole.ReceivedDamageRate or CombatAttributeRole.WeaponDamageRate or CombatAttributeRole.WeaponCriticalChance
        or CombatAttributeRole.WeaponCriticalDamage or CombatAttributeRole.FuryReceivedMask3
        or CombatAttributeRole.ReceivedPeriodicDamageRate or CombatAttributeRole.FuryReceivedMask8
        or CombatAttributeRole.ReceivedDotDamageRate;

    public PlayerIncomingConditionalAttributes IncomingDot(AttributeCondition context)
    {
        string category = context.AttackerCategory ?? (needsAttackerCategory
            ? throw new InvalidDataException("combat-condition-fact-unavailable/attacker-category") : "ordinary");
        return incomingDot.TryGetValue(category, out var row) ? row
            : throw new InvalidDataException("combat-condition-selector-unmapped/incoming-dot");
    }

    public PlayerIncomingConditionalAttributes IncomingPeriodicAttackBasis(AttributeCondition context)
    {
        string category = context.AttackerCategory ?? (needsAttackerCategory
            ? throw new InvalidDataException("combat-condition-fact-unavailable/attacker-category") : "ordinary");
        return incomingAttackBasis.TryGetValue(category, out var row) ? row
            : throw new InvalidDataException("combat-condition-selector-unmapped/periodic-attack-basis");
    }

    private static float NativeValue(PlayerAttributeTotal t) => t.Definition.CombatRole switch
    {
        CombatAttributeRole.CriticalChance or CombatAttributeRole.ReceivedCriticalChance =>
            unchecked((short)CombatDamageMath.Round((float)t.Value * 10f)) / 10f,
        CombatAttributeRole.CriticalDamage or CombatAttributeRole.ReceivedCriticalDamage or CombatAttributeRole.WeaponDamageRate =>
            unchecked((short)checked((int)t.Value)),
        _ => (float)t.Value
    };
}
