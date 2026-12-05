using System.Globalization;

namespace Impact.Server.Domain;

public enum CandidatePlayerSkillChainTravelKind { VisualSpeed, ActionBoundary }

// A local scheduling policy, independent of actor displacement or visual defaults.
// An action with no projectile does not acquire an invented positive speed.
public sealed record CandidatePlayerSkillChainTravel(CandidatePlayerSkillChainTravelKind Kind,
    ushort SkillId, uint Action, string SpellSha256, string ProjectileRaw, string SpeedRaw,
    float Speed, string Provenance)
{
    public bool TryDelay(CurrentTargetedSkillDefinition definition, double distance, out TimeSpan delay)
    {
        delay = default;
        if (definition.RawFields.Count != 87 || definition.AreaShapeMode != 9
            || definition.Kind is not (2 or 18) || definition.TargetMode != 4 || Action is 0 or > 32767
            || definition.SkillId != SkillId || definition.AnimationSelector != Action
            || definition.SpellSha256 != SpellSha256 || definition.RawFields[14] != ProjectileRaw
            || definition.RawFields[16] != SpeedRaw || !double.IsFinite(distance) || distance < 0)
            return false;
        if (Kind == CandidatePlayerSkillChainTravelKind.ActionBoundary)
            return Speed == 0 && ProjectileRaw.Length == 0 && SpeedRaw is "" or "0";
        if (Kind != CandidatePlayerSkillChainTravelKind.VisualSpeed || !float.IsFinite(Speed) || Speed <= 0
            || !float.TryParse(SpeedRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out var original)
            || original != Speed)
            return false;
        var seconds = distance / Speed;
        if (!double.IsFinite(seconds) || seconds > TimeSpan.MaxValue.TotalSeconds - 1) return false;
        delay = TimeSpan.FromSeconds(seconds);
        return true;
    }
}
