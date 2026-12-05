namespace Impact.Server.Domain;

public enum ScenePlayerAirSkillKind { Glide, Dive }
public sealed record ScenePlayerAirSkillSource(CandidateCombatEffectRuntime Runtime, ScenePlayerAirSkillKind Kind);

// Owned by one accepted cast, never a durable height or a reusable report.
internal sealed record ScenePlayerAirSkillAdmission(CombatEffectEntity Owner,
    ScenePlayerAirSkillSource Source, CandidateActiveAirMotion Flight, float HeightOffset);

public sealed record SceneActorAirMotionSnapshot(CombatEffectEntity Owner, TimeSpan StartedAt, JumpMotion Motion)
{
    public bool VictimFloat { get; init; }
    public long Generation { get; init; }
}
