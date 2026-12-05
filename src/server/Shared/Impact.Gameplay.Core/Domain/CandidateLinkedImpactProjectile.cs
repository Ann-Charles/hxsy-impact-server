using System.Globalization;

namespace Impact.Server.Domain;

// Separate from the advanced skill's early auxiliary launch. This current
// ordinary-player class launches only from a committed, non-missed effect hit.
public sealed record CandidateLinkedImpactProjectile(float Speed, string Provenance)
{
    public static CandidateLinkedImpactProjectile Read(ScenePlayerTargetSkillProfile parent,
        CurrentTargetedSkillDefinition child, int projectileVisualIndex)
    {
        var source = parent.Definition;
        const ulong allowedFlags = (1UL << 37) | 32;
        if (source is not { Kind: 2, TargetMode: 4, AreaShapeMode: 0, AnimationSelector: > 0, WeaponMask: > 0 }
            || child is not { Kind: 2, TargetMode: 4, AreaShapeMode: 1, AnimationSelector: 0 }
            || source.RawFields.Count != 87 || child.RawFields.Count != 87
            || source.SpellSha256.Length != 64 || source.SpellSha256 != child.SpellSha256
            || source.FormulaSha256.Length != 64 || source.FormulaSha256 != child.FormulaSha256
            || (source.DefinitionFlags & ~allowedFlags) != 0 || (child.DefinitionFlags & ~allowedFlags) != 0
            || child.WeaponMask != 0 && child.WeaponMask != source.WeaponMask
            || source.SpellGroup == 0 || source.SpellGroup != child.SpellGroup
            || child.RawFields[3] != "-1" || !Zero(child.RawFields[31])
            || child.AdditionalRootEffects is not null || child.PairedChargeEffects is not null || child.GroundField is not null
            || child.EffectIds.Count == 0 || child.EffectIds.Distinct().Count() != child.EffectIds.Count
            || child.RootEffects is not { CandidateProbabilityPercent: 100, CandidateDurationTenths: > 0 and <= short.MaxValue }
            || child.Damage.Attribute is < 0 or > 6
            || child.Damage.AttackOffset == 0 && child.Damage.Damage == 0
                && child.Damage.AttrPlus == 0 && child.Damage.AttrPlusRate == 0
            || !float.IsFinite(child.MaximumRange) || child.MaximumRange <= 0
            || !float.IsFinite(child.AreaShapeExtent) || child.AreaShapeExtent <= 0
            || projectileVisualIndex < 0 || projectileVisualIndex >= child.RawFields.Count
            || child.RawFields[projectileVisualIndex].Length == 0
            || !float.TryParse(child.RawFields[16], NumberStyles.Float, CultureInfo.InvariantCulture, out var speed)
            || !float.IsFinite(speed) || speed <= 0)
            throw new InvalidDataException("linked-impact-projectile-current-player-shape-unqualified");
        int[] zeroColumns = [3, 35, 36, 37, 42, 44, 45, 46, 47, 48, 49, 50, 51, 52, 53, 80, 81, 82, 83];
        if (zeroColumns.Any(column => !Zero(child.RawFields[column - 1])))
            throw new InvalidDataException("linked-impact-projectile-extra-child-controls-unqualified");
        var count = parent.HitOffsets.Count;
        if (count == 0 || parent.EffectKeys?.Count != count || parent.CutPresentations?.Count != count
            || !parent.EffectKeys[^1] || parent.EffectKeys.Take(count - 1).Any(key => key)
            || parent.AnimationDuration <= TimeSpan.Zero
            || parent.HitOffsets.Any(offset => offset < TimeSpan.Zero || offset > parent.AnimationDuration)
            || parent.HitOffsets.Zip(parent.HitOffsets.Skip(1)).Any(pair => pair.First > pair.Second))
            throw new InvalidDataException("linked-impact-projectile-complete-parent-timeline-unqualified");
        return new(speed, "Current ordinary-player linked shape1, same group and complete terminal effect-hit timeline; local committed-hit launch policy");
    }

    private static bool Zero(string raw) => raw is "" or "0";
}
