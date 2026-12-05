namespace Impact.Server.Domain;

// Type4 target-centered circle from V15 CSpellToLife::HitTest AB9FE0.
// Radius is the server area policy adapted from Spell AreaShapeExtent; client
// warning shapes may interpret the extent as an angle instead. It is independent
// of the current cast range. Relationships/effects and final target attributes
// remain qualifications supplied by the current scene/catalog adapters.
public sealed record ScenePlayerTargetSkillAreaPolicy(float Radius,
    IReadOnlyDictionary<uint, CandidatePlayerMeleeTarget> BiologyTargets,
    Func<SceneKnownEnchantState, bool> TargetEffectsQualified, string Provenance)
{
    public ScenePoint? Center { get; init; }
    public uint ShapeMode { get; init; }
    public float ForwardRange { get; init; }
    // Current col42 for shape9: total victims, including the first victim.
    // Description-correlated candidate until the current native consumer is mapped.
    public int ChainLinks { get; init; }
    public float ChainSpeed { get; init; }
    public CandidatePlayerSkillChainTravel? ChainTravel { get; init; }
    public Func<SceneKnownEnchantState, PlayerBattleAttributeSnapshot?, bool>? TargetAttributesQualified { get; init; }
    public Func<SceneKnownEnchantState, PlayerBattleAttributeSnapshot?, string?>? TargetAttributesDiagnostic { get; init; }
    public static bool Contains(ScenePoint center, ScenePoint candidate, float radius, float bodyRadius)
    {
        if (!float.IsFinite(radius) || radius <= 0 || !float.IsFinite(bodyRadius) || bodyRadius < 0
            || !float.IsFinite(center.X) || !float.IsFinite(center.Y)
            || !float.IsFinite(candidate.X) || !float.IsFinite(candidate.Y)) return false;
        float combined = radius + bodyRadius;
        float dx = candidate.X - center.X;
        float dy = candidate.Y - center.Y;
        float squared = dx * dx + dy * dy;
        float limit = combined * combined;
        return float.IsFinite(combined) && float.IsFinite(squared) && float.IsFinite(limit) && squared < limit;
    }

    public bool Contains(ScenePoint source, ScenePoint aimedAt, ScenePoint candidate, float bodyRadius)
    {
        if (ShapeMode is not (1 or 16)) return Contains(Center ?? aimedAt, candidate, Radius, bodyRadius);
        if (ShapeMode == 1) return ContainsLine(source, aimedAt, candidate, Radius, ForwardRange, bodyRadius);
        if (!float.IsFinite(bodyRadius) || bodyRadius < 0 || !float.IsFinite(Radius) || Radius <= 0
            || !float.IsFinite(candidate.X) || !float.IsFinite(candidate.Y)) return false;
        var dx = aimedAt.X - source.X; var dy = aimedAt.Y - source.Y;
        var length = MathF.Sqrt(dx * dx + dy * dy);
        if (!float.IsFinite(length) || !float.IsFinite(ForwardRange) || ForwardRange <= 0) return false;
        var x = candidate.X - source.X; var y = candidate.Y - source.Y;
        // A selected actor whose body overlaps the caster needs no aim vector.
        // Do not invent a direction for other actors in a degenerate cone.
        if (length == 0) return x * x + y * y <= bodyRadius * bodyRadius;
        var along = (x * dx + y * dy) / length;
        if (!Contains(source, candidate, ForwardRange, bodyRadius) || Radius is <= 0 or > 360) return false;
        var distance = MathF.Sqrt(x * x + y * y);
        if (distance <= bodyRadius) return true;
        var allowance = MathF.Asin(Math.Clamp(bodyRadius / distance, 0, 1));
        return MathF.Acos(Math.Clamp(along / distance, -1, 1)) <= Radius * MathF.PI / 360 + allowance;
    }

    public static bool ContainsLine(ScenePoint source, ScenePoint aimedAt, ScenePoint candidate,
        float width, float range, float bodyRadius)
    {
        if (!float.IsFinite(width) || width <= 0 || !float.IsFinite(range) || range <= 0
            || !float.IsFinite(bodyRadius) || bodyRadius < 0 || !float.IsFinite(source.X) || !float.IsFinite(source.Y)
            || !float.IsFinite(aimedAt.X) || !float.IsFinite(aimedAt.Y)
            || !float.IsFinite(candidate.X) || !float.IsFinite(candidate.Y)) return false;
        var dx = aimedAt.X - source.X; var dy = aimedAt.Y - source.Y;
        var length = MathF.Sqrt(dx * dx + dy * dy);
        if (!float.IsFinite(length)) return false;
        var x = candidate.X - source.X; var y = candidate.Y - source.Y;
        if (length == 0) return x * x + y * y <= bodyRadius * bodyRadius;
        // Selection and7014 interception use the same finite rectangle/circle
        // contact. A corner outside the rounded body footprint cannot become
        // a damage victim while escaping the shared blocking geometry.
        return CandidateLinearSkillGeometry.TryContact(source, aimedAt, candidate, width, range, bodyRadius, out _);
    }
}
