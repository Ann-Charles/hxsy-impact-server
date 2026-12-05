namespace Impact.Server.Domain;

public sealed record CombatPeriodicElementSkillBonus(short PercentagePoints, int Before, int After,
    CombatElementSet Attacks, CombatAttributeReadStamp Source, string Provenance);

public static partial class CombatDamageCalculator
{
    private const string PeriodicElementSkillBonusEvidence =
        "Current elemental skill-damage descriptions including2115; local Spell-origin periodic post-B5/critical pre-recipient single skill-rate stage-v1";

    private static short? SelectPeriodicElementSkillBonus(PeriodicHealthDamageRequest request)
    {
        var command = request.Command;
        // These are recovery, HP costs or literal HP operations, not an
        // elemental skill formula. Do not turn their parent spell into one.
        if (command.EffectKind != 2 || command.CasterRecoveryRate is not null || command.TopLevelSpellRecovery
            || command.UsesTargetMaxHp || command.FixedDamageAmount is not null || command.FixedHealthAmount is not null
            || request.TargetAttributes?.Snapshot.ActorId == request.Attributes.Snapshot.ActorId)
            return null;
        var channels = request.Attributes.Snapshot.Totals
            .Where(total => total.Definition.CombatRole == CombatAttributeRole.SkillSelfRate && total.Value != 0).ToArray();
        if (channels.Length == 0) return null;
        foreach (var total in channels)
        {
            var element = total.Definition.Condition.SkillElement;
            if (element is not (>= 0 and <= 6) || total.Definition.Condition != new AttributeCondition(SkillElement: element)
                || total.Definition.Id != CombatModifierAttributeChannels.ElementId(CandidateEffectElementField.SelfSpellRate, (byte)element.GetValueOrDefault())
                || total.Definition.Stage != AttributeStage.OutgoingDamage || total.Definition.Unit != AttributeUnit.PercentagePoints
                || total.Rule.Merge != AttributeMerge.Add || total.Sources.Count == 0)
                throw new InvalidDataException("periodic-element-skill-channel-unqualified/" + total.Definition.Id);
        }
        if (command.Spell is not { Damage.Attribute: >= 0 and <= 6 } spell)
            throw new InvalidDataException("periodic-element-skill-spell-origin-unavailable");
        if (request.Attributes.Context.SkillElement != spell.Damage.Attribute)
            throw new InvalidDataException("periodic-element-skill-context-mismatch");
        // ReadRole preserves existing signed-WORD narrowing and identity-set
        // matching. Each channel contributes once, including2163 membership.
        var rate = ReadRole(request.Attributes, CombatAttributeRole.SkillSelfRate);
        return rate == 0 ? null : rate;
    }

    private static CandidatePeriodicHealthResult ApplyPeriodicElementSkillBonus(CandidatePeriodicHealthResult result,
        short? rate, PeriodicHealthDamageRequest request)
    {
        if (rate is null || result.SignedChange >= 0) return result;
        var damage = checked(-result.SignedChange);
        var after = Math.Max(0, CombatDamageMath.Round(damage * Math.Max(0f, 100f + rate.Value) / 100f));
        return result with
        {
            SignedChange = checked(-after),
            ElementSkillBonus = new(rate.Value, damage, after,
                request.Attributes.Context.SkillElements ?? CombatElementSet.Single(request.Command.Spell!.Damage.Attribute),
                new(request.Attributes.Snapshot.ActorId, request.Attributes.Snapshot.Generation, request.Attributes.Snapshot.Revision),
                PeriodicElementSkillBonusEvidence)
        };
    }
}
