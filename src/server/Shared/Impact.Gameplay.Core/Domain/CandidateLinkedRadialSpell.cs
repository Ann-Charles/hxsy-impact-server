using System.Globalization;

namespace Impact.Server.Domain;

// Current shape13 presentation geometry. Ray count is not a damage-hit count.
// Original49 remains source data: no qualified lifetime consumer was found.
public sealed record CandidateLinkedRadialSpellPattern(int RayCount, float Range, float Width,
    float ProjectileSpeed, float SpreadDegrees, bool CircularDistribution, string Original49Raw)
{
    public IReadOnlyList<ScenePoint> Endpoints(ScenePoint center, ScenePoint heading)
    {
        var length = MathF.Sqrt(heading.X * heading.X + heading.Y * heading.Y);
        if (RayCount is < 2 or > 64 || !float.IsFinite(center.X) || !float.IsFinite(center.Y)
            || !float.IsFinite(length) || length <= 0 || !float.IsFinite(Range) || Range <= 0
            || !float.IsFinite(SpreadDegrees) || SpreadDegrees is < 0 or > 360)
            throw new InvalidDataException("linked-radial-geometry-unqualified");
        var dx = heading.X / length; var dy = heading.Y / length;
        var endpoints = new ScenePoint[RayCount];
        for (var index = 0; index < endpoints.Length; index++)
        {
            // Current14048A300: explicit spread, otherwise full circle for a
            // nonzero original48, or a 270-degree fan for original48 zero.
            var angle = SpreadDegrees != 0
                ? (SpreadDegrees * index / (RayCount - 1) - SpreadDegrees / 2) * (MathF.PI / 180)
                : CircularDistribution ? 2 * MathF.PI * index / RayCount
                : 1.5f * MathF.PI * index / (RayCount - 1) - .75f * MathF.PI;
            var sine = MathF.Sin(angle); var cosine = MathF.Cos(angle);
            var point = new ScenePoint(center.X + (dx * cosine - dy * sine) * Range,
                center.Y + (dx * sine + dy * cosine) * Range);
            if (!float.IsFinite(point.X) || !float.IsFinite(point.Y))
                throw new InvalidDataException("linked-radial-endpoint-unqualified");
            endpoints[index] = point;
        }
        return Array.AsReadOnly(endpoints);
    }
}

public sealed record ScenePlayerRadialPresentation(CandidateLinkedRadialSpellPattern Pattern,
    IReadOnlyList<ScenePoint> Endpoints);

public static class CandidateLinkedRadialSpell
{
    public static CandidateLinkedRadialSpellPattern Read(CurrentTargetedSkillDefinition parent,
        CurrentTargetedSkillDefinition child, int projectileVisualIndex)
    {
        var raw = child.RawFields;
        if (parent.Kind is not (2 or 18) || parent.TargetMode != 4 || parent.WeaponMask == 0
            || child.Kind is not (2 or 18) || child.TargetMode != 4 || child.AreaShapeMode != 13
            || child.AnimationSelector != 0 || child.WeaponMask != parent.WeaponMask
            || child.SpellSha256.Length != 64 || child.SpellSha256 != parent.SpellSha256
            || !HasCurrentLink(parent, child.SkillId)
            || raw.Count != 87 || raw[3] != "-1" || raw[31] is not ("" or "0")
            || raw.Skip(49).Take(4).Any(value => value.Length != 0) || child.AdditionalRootEffects is not null
            || child.Damage.Attribute is < 0 or > 6 || child.EffectIds.Count == 0
            || child.RootEffects is not { CandidateDurationTenths: > 0 }
            || child.Damage.AttackOffset == 0 && child.Damage.Damage == 0
                && child.Damage.AttrPlus == 0 && child.Damage.AttrPlusRate == 0
            || projectileVisualIndex < 0 || projectileVisualIndex >= raw.Count || raw[projectileVisualIndex].Length == 0
            || !float.IsFinite(child.MaximumRange) || child.MaximumRange <= 0
            || !float.IsFinite(child.AreaShapeExtent) || child.AreaShapeExtent <= 0)
            throw new InvalidDataException("linked-radial-current-player-child-shape-unqualified");
        var rays = Integer(raw[41], "original42", false);
        var spread = Integer(raw[46], "original47", true);
        var distribution = Integer(raw[47], "original48", true);
        _ = Integer(raw[48], "original49", true);
        if (rays is < 2 or > 64 || spread > 360
            || !float.TryParse(raw[16], NumberStyles.Float, CultureInfo.InvariantCulture, out var speed)
            || !float.IsFinite(speed) || speed <= 0)
            throw new InvalidDataException("linked-radial-ray-controls-or-speed-unqualified");
        return new(rays, child.MaximumRange, child.AreaShapeExtent, speed, spread, distribution != 0, raw[48]);
    }

    private static int Integer(string value, string label, bool emptyZero)
        => value.Length == 0 && emptyZero ? 0
            : int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 0
                ? number : throw new InvalidDataException("linked-radial-" + label + "-nonnegative-integer-required");

    private static bool HasCurrentLink(CurrentTargetedSkillDefinition parent, ushort child)
    {
        if (parent.RawFields.Count != 87) return false;
        var parts = parent.RawFields[52].Split('$');
        return parts.Length == 3 && ushort.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            && id == child && ushort.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var count)
            && count > 0 && parts[2] == "0";
    }
}
