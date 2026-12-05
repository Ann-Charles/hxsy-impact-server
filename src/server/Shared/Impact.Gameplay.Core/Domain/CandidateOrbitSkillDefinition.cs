using System.Globalization;

namespace Impact.Server.Domain;

// Draft current-layout reader. The caller must independently prove the whole
// parent fixed-emitter graph and its explicit lifetime; no sample fallback.
public static class CandidateOrbitSkillDefinition
{
    public static CandidateOrbitSkillPattern Read(CurrentTargetedSkillDefinition child, TimeSpan qualifiedLifetime, int projectileVisualIndex)
    {
        var raw = child.RawFields;
        if (child is not { Kind: 2, TargetMode: 4, AreaShapeMode: 11, AnimationSelector: 0 }
            || child.Damage.Attribute is < 0 or > 6 || raw.Count <= 52 || child.EffectIds.Count == 0
            || projectileVisualIndex < 0 || projectileVisualIndex >= raw.Count || raw[projectileVisualIndex].Length == 0
            || !KnownZero(raw[47]) || raw[51].Length != 0)
            throw new InvalidDataException("linked-orbit-current-shape-or-unknown-controls-unqualified");
        var layers = PositiveInteger(raw[41], "original42");
        var samples = PositiveInteger(raw[49], "original50");
        var turns = PositiveInteger(raw[50], "original51");
        var pitch = child.AreaShapeExtent + Number(raw[46], "original47", emptyZero: true);
        var firstRadius = child.AreaShapeExtent / 2 + Number(raw[48], "original49", emptyZero: true);
        var visualSpeed = Number(raw[16], "original17", emptyZero: false);
        var pattern = new CandidateOrbitSkillPattern(layers, samples, firstRadius, pitch,
            child.AreaShapeExtent / 2, turns, qualifiedLifetime, visualSpeed, child.MaximumRange);
        CandidateOrbitSkillGeometry.Validate(pattern);
        return pattern;
    }

    private static bool KnownZero(string value) => value.Length == 0 || value == "0";
    private static int PositiveInteger(string value, string label)
        => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0
            ? number : throw new InvalidDataException("linked-orbit-" + label + "-positive-integer-required");
    private static float Number(string value, string label, bool emptyZero)
        => value.Length == 0 && emptyZero ? 0
            : float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && float.IsFinite(number)
                ? number : throw new InvalidDataException("linked-orbit-" + label + "-finite-number-required");
}
