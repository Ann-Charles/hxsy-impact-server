using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed record CurrentPlayerSkillChainPolicy(int Links, float Radius,
    CandidatePlayerSkillChainTravel Travel, string Provenance);

public static class ClientPlayerSkillChainCatalog
{
    public static bool TryCreate(ScenePlayerTargetSkillProfile profile,
        out CurrentPlayerSkillChainPolicy? policy, out string? reason)
    {
        policy = null;
        reason = "skill-chain-current-action-source-unqualified";
        var definition = profile.Definition;
        if (definition.SpellSha256 != ClientSpellRootFieldEvidence.SourceSha256
            || definition.RawFields.Count != 87 || definition.Kind is not (2 or 18)
            || definition.TargetMode != 4 || definition.AreaShapeMode != 9
            || definition.AnimationSelector is 0 or > 32767
            || !uint.TryParse(definition.RawFields[3], NumberStyles.None, CultureInfo.InvariantCulture, out var action)
            || action != definition.AnimationSelector || profile.AnimationDuration <= TimeSpan.Zero
            || profile.AnimationDuration > TimeSpan.FromSeconds(600) || profile.HitOffsets.Count == 0
            || profile.HitOffsets.Any(offset => offset < TimeSpan.Zero || offset > TimeSpan.FromSeconds(600))
            || profile.EffectKeys?.Count != profile.HitOffsets.Count
            || profile.CutPresentations?.Count != profile.HitOffsets.Count) return false;
        if (!int.TryParse(definition.RawFields[41], NumberStyles.None, CultureInfo.InvariantCulture, out var links)
            || links is < 1 or > 128)
        { reason = "skill-chain-link-count-unqualified"; return false; }
        if (!int.TryParse(definition.RawFields[46], NumberStyles.None, CultureInfo.InvariantCulture, out var radius)
            || radius <= 0)
        { reason = "skill-chain-search-radius-unqualified: original47"; return false; }
        var raw = definition.RawFields[16];
        var projectile = definition.RawFields[14];
        CandidatePlayerSkillChainTravelKind kind;
        float speed;
        if (raw is "" or "0" && projectile.Length == 0)
        {
            if (profile.Preparation is not null || profile.KeepingInterval is not null || profile.Charge is not null
                || profile.Movement is not null || profile.ActiveAirSkill is not null || definition.RawFields[52].Length != 0)
            { reason = "skill-chain-action-boundary-conflicting-movement-or-release-family"; return false; }
            kind = CandidatePlayerSkillChainTravelKind.ActionBoundary;
            speed = 0;
        }
        else if (float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out speed)
            && float.IsFinite(speed) && speed > 0)
            kind = CandidatePlayerSkillChainTravelKind.VisualSpeed;
        else
        { reason = "skill-chain-travel-speed-unqualified: projectile-or-speed-family"; return false; }
        var provenance = "Impact .58 current shape9/original42 bounded total victims and original47 search-radius candidate; "
            + (kind == CandidatePlayerSkillChainTravelKind.ActionBoundary
                ? "qualified current Motion action with no original15 projectile and empty/zero original17: local no-flight hop at previous completed action boundary, each hop anchored to its complete current hit-key timeline; no speed substitution"
                : "positive original17 visual speed used as explicit local per-hop damage scheduling candidate; not an official combat timer");
        var travel = new CandidatePlayerSkillChainTravel(kind, definition.SkillId, action, definition.SpellSha256,
            projectile, raw, speed, provenance);
        policy = new(links, radius, travel, provenance);
        reason = null;
        return true;
    }
}
