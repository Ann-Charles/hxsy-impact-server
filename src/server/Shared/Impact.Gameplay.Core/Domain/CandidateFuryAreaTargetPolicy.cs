namespace Impact.Server.Domain;

/// <summary>Definition part of V15 mode4/friend0 Effect2Targets. The caller
/// separately requires the live same-scene, ordinary unowned actor's current
/// enemy relationship and normal state. This does not qualify PvP, pets or NPCs.</summary>
public static class CandidateFuryAreaTargetPolicy
{
    public static bool TryQualify(SceneBiologyDefinition definition, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (LocalSceneInteraction.FromDefinition(definition).Type != 5
            || definition.TemplateFlags is not { } flags
            || definition.CandidateAiMovement?.Runtime is not { Field9: 0 })
        { reason = "unknown-or-special-fury-area-biology-state"; return false; }
        // Current original12 is a proven QWORD; its bit15 protection is the
        // V15 AF7262 candidate. C_Ai original9/Field9 only limits this branch
        // to the supported ordinary AI subset (keep-distance is not implemented).
        // It does not represent V15 AI+313 movement invulnerability: the live
        // caller must independently require that runtime state to be false.
        if ((flags & 0x8000UL) != 0)
        { reason = "protected-fury-area-biology-definition"; return false; }
        reason = null;
        return true;
    }

    public static bool TryCreate(SceneBiologyDefinition definition,
        out SceneBiologyPlayerCombatProfile? target, out string? reason)
    {
        target = null;
        return TryQualify(definition, out reason)
            && SceneBiologyPlayerCombatProfile.TryCreate(definition, out target, out reason);
    }

    public static bool WithinRadius(ScenePoint source, ScenePoint target, float radius)
    {
        if (!float.IsFinite(source.X) || !float.IsFinite(source.Y)
            || !float.IsFinite(target.X) || !float.IsFinite(target.Y)
            || !float.IsFinite(radius) || radius < 0)
            throw new ArgumentOutOfRangeException(nameof(radius));
        // Native A2DD70 uses float32 XY only and includes equality. No model
        // radius or melee padding enters this7001 selection.
        float dx = target.X - source.X;
        float dy = target.Y - source.Y;
        return dx * dx + dy * dy <= radius * radius;
    }
}
