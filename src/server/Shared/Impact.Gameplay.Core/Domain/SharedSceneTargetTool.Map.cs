namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    // Capture is qualification only. The caller subsequently reserves both
    // source and this exact target incarnation with TryReserveMapAction.
    public ToolTargetAuthority? CaptureMapTargetTool(ScenePlayerLease source, uint targetId,
        TargetToolDefinition definition)
    {
        lock (gate)
        {
            RequireNoHealthTransaction(); UpdateActors();
            if (!TryQualifyTargetTool(source, targetId, definition, out var player, out var target, out _)
                || !player.CombatControls.IsComplete
                || player.CombatControls.Counts.GetValueOrDefault(CandidateEffectControl.NoItem) != 0)
                return null;
            return new(WireToolActor(player.Actor), WireToolActor(target.Actor), target.Incarnation, Key.MapId);
        }
    }

    public void ValidateMapTargetTool(Guid operation, ScenePlayerLease source,
        TargetToolDefinition definition, ToolTargetAuthority authority)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (operation == Guid.Empty || executingMapReservation != operation
                || mapActorReservations.GetValueOrDefault(new(source.ActorId, source.Token)) != operation
                || mapActorReservations.GetValueOrDefault(new(authority.Target.ActorId, authority.Incarnation)) != operation
                || !TryQualifyTargetTool(source, authority.Target.ActorId, definition,
                    out var player, out var target, out _)
                || target.Incarnation != authority.Incarnation || authority.SceneKey != Key.MapId
                || WireToolActor(player.Actor) != authority.Player || WireToolActor(target.Actor) != authority.Target
                || !player.CombatControls.IsComplete
                || player.CombatControls.Counts.GetValueOrDefault(CandidateEffectControl.NoItem) != 0
                || biologyDeaths.ContainsKey(target.Actor.ActorId) || deathSequence == long.MaxValue || version == long.MaxValue)
                throw new InvalidDataException("target-tool-map-reservation-changed");
            _ = elapsed + TimeSpan.FromMilliseconds(policy.BiologyDeathDelayMilliseconds);
        }
    }

    // Same terminal scene algorithm as the local memory entrance. No drop,
    // offensive hit or asset mutation is invented by a tool removal.
    public void InstallMapTargetTool(Guid operation, ScenePlayerLease source,
        TargetToolDefinition definition, ToolTargetAuthority authority)
    {
        lock (gate)
        {
            ValidateMapTargetTool(operation, source, definition, authority);
            var target = actors[authority.Target.ActorId];
            target.RewardOwnerCharacterId = null;
            CommitHealth(target, 0, target.Actor.MaxHp, null, triggerEquipment: false);
            biologyDeaths[target.Actor.ActorId] = biologyDeaths[target.Actor.ActorId]
                with { RewardOwnerCharacterId = null, IsToolRemoval = true };
        }
    }

    private static SharedSceneActor WireToolActor(SharedSceneActor actor) => actor with
    { Attributes = null, CombatCache = null, OffensiveCache = null, CombatCacheRevision = 0,
        OffensiveCacheRevision = 0, PatrolMotion = null, AiState = null };
}
