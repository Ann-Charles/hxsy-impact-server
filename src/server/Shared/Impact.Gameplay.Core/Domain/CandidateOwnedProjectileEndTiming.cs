using System.Globalization;

namespace Impact.Server.Domain;

// This is a local server settlement policy, not a recovered Motion hit key or
// a projectile flight/collision implementation. The source action stays intact.
public sealed record CandidateOwnedProjectileEndTiming(TimeSpan SettlementAt,
    string ProjectileVisualRaw, float VisualSpeed, MotionTimelineDefinition Timeline,
    string Provenance)
{
    public static bool TryCreate(SceneBiologyDefinition biology, CurrentTargetedSkillDefinition spell,
        MotionTimelineDefinition timeline, out CandidateOwnedProjectileEndTiming? timing, out string? reason)
    {
        timing = null;
        reason = "owned-projectile-end-plain-definition-unqualified";
        if (LocalSceneInteraction.FromDefinition(biology).Type != 4 || biology.RawFields.Count != 71
            || spell is not { Kind: 6, TargetMode: 4, AreaShapeMode: 8, AnimationSelector: > 0,
                WeaponMask: 0, CombatEffectCategory: 2, DefinitionFlags: 0 }
            || spell.RawFields.Count != 87 || spell.SpellSha256.Length != 64 || spell.FormulaSha256.Length != 64
            || spell.EffectIds.Count != 0 || spell.EnchantId != 0 || spell.AdditionalRootEffects is not null
            || spell.PairedChargeEffects is not null || spell.GroundField is not null
            || spell.Damage.Attribute is < 0 or > 6 || spell.Damage.AttrPlus != 0 || spell.Damage.AttrPlusRate != 0
            || spell.Damage.AttackOffset <= 0 || spell.Damage.Damage == 0 || spell.CooldownTenths < 0
            || !float.IsFinite(spell.MaximumRange) || spell.MaximumRange <= 0
            || !float.IsFinite(spell.AreaShapeExtent) || spell.AreaShapeExtent <= 0
            || biology.MotionModel is not { StaticModelLinkConfirmed: true } model
            || biology.ModelActions?.FindAction(checked((int)spell.AnimationSelector)) is null
            || timeline.ModelKey != model.ModelKey || timeline.ActionId != spell.AnimationSelector
            || timeline.SourceTable != "Motion.ini" || timeline.FormatVersion != 106 || timeline.SourceSha256.Length != 64)
            return false;

        // Complete plain graph: only identity/text, retained visual controls,
        // ordinary cooldown/geometry and sourced damage inputs may be nonzero.
        // In particular selector/held/keeping/link/root/extra-root/mode controls
        // are not silently discarded. Original42 stays an ordinal raw vector;
        // its single positive item is neither a server hit nor ray count here.
        int[] retainedColumns = [1, 2, 4, 9, 15, 16, 17, 20, 22, 23, 27, 29, 30, 33,
            38, 39, 40, 41, 42, 46, 56, 59, 60, 87];
        for (var column = 1; column <= spell.RawFields.Count; column++)
            if (!retainedColumns.Contains(column) && spell.RawFields[column - 1] is not ("" or "0"))
            {
                reason = $"owned-projectile-end-extra-control-unqualified/original{column}={spell.RawFields[column - 1]}";
                return false;
            }
        var raw = spell.RawFields;
        if (!PositiveFloat(raw[16], out var speed) || !Projectile(raw[14])
            || !ushort.TryParse(raw[41], NumberStyles.None, CultureInfo.InvariantCulture, out var raw42) || raw42 == 0
            || raw[45].Length != 0 && !PositiveFloat(raw[45], out _))
        { reason = "owned-projectile-end-visual-or-original42-layout-unqualified"; return false; }

        reason = "owned-projectile-end-complete-motion-unqualified";
        if (timeline.DeclaredKeyCount != 2 || timeline.Keys.Count != 2
            || timeline.Keys.Count(k => k.Name == "start" && k.TimeSeconds == 0) != 1
            || timeline.Keys.Count(k => k.Name == "end" && float.IsFinite(k.TimeSeconds) && k.TimeSeconds > 0
                && k.TimeSeconds < TimeSpan.MaxValue.TotalSeconds) != 1
            || timeline.Keys.Any(k => k.RawFields.Count != 19 || k.Name is not ("start" or "end")
                || k.RawFields.Skip(5).Take(13).Any(value => !ZeroMotionArgument(value))))
            return false;
        var end = timeline.Keys.Single(k => k.Name == "end");
        var settlement = TimeSpan.FromSeconds(end.TimeSeconds);
        if (settlement <= TimeSpan.Zero) return false;
        timing = new(settlement, raw[14], speed, timeline,
            "Current owned interaction4 plain kind6/target4/shape8, complete KFM action and start/end-only Motion; "
            + "local one-settlement-at-original-End policy; reaction0/no-effect-key; no native hit key, flight or collision claim");
        reason = null;
        return true;
    }

    private static bool PositiveFloat(string value, out float number)
        => float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)
            && float.IsFinite(number) && number > 0;

    private static bool ZeroMotionArgument(string value)
        => value.Length == 0 || float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            && float.IsFinite(number) && number == 0;

    private static bool Projectile(string raw)
    {
        var parts = raw.Split('$');
        return parts.Length is 1 or 2 && parts[0].Length > 1 && parts[0][0] == 's'
            && uint.TryParse(parts[0].AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var resource) && resource != 0
            && (parts.Length == 1 || PositiveFloat(parts[1], out _));
    }
}
