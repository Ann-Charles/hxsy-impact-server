namespace Impact.Server.Domain;

// Current macro2134 parameters, V15 B27820/B27DB0 candidate state policy.
// This is transient Map state; it never becomes a second equipment owner.
public sealed record CandidateRideCommand(int SourceSlot, uint PictureId, byte Mode, int AttackRange,
    byte Seats, bool FixedMovement);
public sealed record MountDefinition(uint TemplateId, uint EffectId, CandidateRideCommand Ride,
    IReadOnlyList<uint> Restrictions, string Provenance);
public sealed record SceneMountSource(long InstanceId, MountDefinition Definition, uint ExpiresUtcSeconds,
    byte OriginalMovementFlags);
public sealed record SceneMountState(SceneMountSource Source, Guid EffectInstance, CandidateRideCommand Ride);

// The exact removable instance, qualified before the joint commit. The same
// root may legitimately install another effect/profile cut before this removal.
public sealed class SceneMapPreparedMountRemoval
{
    internal SceneMapPreparedEffects Before { get; }
    internal CombatEffectEntity Owner { get; }
    internal Guid Instance { get; }
    internal bool Installed;
    internal SceneMapPreparedMountRemoval(SceneMapPreparedEffects before, CombatEffectEntity owner, Guid instance)
    { Before = before; Owner = owner; Instance = instance; }
}
