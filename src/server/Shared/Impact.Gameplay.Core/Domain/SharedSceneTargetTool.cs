using System.Diagnostics.CodeAnalysis;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    // Capture target identity/distance, claim its incarnation and persist outside the world gate.
    // No ordinary attack admission, loot, transport or callback re-entry.
    public bool TryCommitTargetTool<T>(ScenePlayerLease lease, uint targetId, TargetToolDefinition definition,
        Func<ToolTargetAuthority, T> persist, [NotNullWhen(true)] out T? result, out string? diagnostic) where T : class
    {
        ArgumentNullException.ThrowIfNull(definition); ArgumentNullException.ThrowIfNull(persist);
        lock (gate)
        {
            RequireNoHealthTransaction(); UpdateActors(); result = null;
            if (TryQualifyTargetTool(lease, targetId, definition, out var player, out var target, out diagnostic))
            {
                var authority = new ToolTargetAuthority(player.Actor, target.Actor, target.Incarnation, Key.MapId);
                var key = new CombatEffectEntity(targetId, target.Incarnation);
                var reservation = new TargetHealthReservation(target);
                targetHealthReservations.Add(key, reservation);
                bool committed = false;
                try
                {
                    result = RunPlayerResourceCommit(lease, player, () => persist(authority));
                    if (result is null) throw new InvalidDataException("Target tool storage must return its committed receipt.");
                    committed = true;
                    // Release before terminal HP publication. A retired/replaced
                    // target never turns a successful transaction into a retry.
                    targetHealthReservations.Remove(key);
                    if (TryControlOwner(key, out var current) && ReferenceEquals(current, target))
                    {
                        target.RewardOwnerCharacterId = null;
                        CommitHealth(target, 0, target.Actor.MaxHp, null);
                        if (biologyDeaths.TryGetValue(targetId, out var death))
                            biologyDeaths[targetId] = death with { RewardOwnerCharacterId = null, IsToolRemoval = true };
                    }
                    else diagnostic = "tool-committed-target-retired";
                }
                finally { ReleaseTargetHealthReservation(key, reservation, committed); }
                return true;
            }
            return false;
        }
    }

    private static bool TargetToolChecksReject(TargetToolDefinition definition, uint biologyId)
        => definition.Checks.Count == 0 || definition.Checks.Any(c => biologyId < c.Minimum || biologyId > c.Maximum);

    private bool TryQualifyTargetTool(ScenePlayerLease lease, uint targetId, TargetToolDefinition definition,
        [NotNullWhen(true)] out Entry? player, [NotNullWhen(true)] out Entry? target, out string? diagnostic,
        bool ownsResourceReservation = false)
    {
        target = null; diagnostic = null;
        if (PlayerResourcesPending(lease) && !(ownsResourceReservation && OwnsPlayerResourceCallback(lease))
            || !TryPlayer(lease, out player) || !player.Actor.IsAlive)
        { player = null; diagnostic = "no-live-player-lease"; }
        else if (!actors.TryGetValue(targetId, out target) || target.Actor.Kind != SceneActorKind.Biology
            || !target.Actor.IsAlive || targetHealthReservations.ContainsKey(new(targetId, target.Incarnation)))
            diagnostic = "no-live-biology-target";
        else if (definition.TargetMode == 4 && !target.Actor.IsOffensiveTarget
            || definition.Parameter2Raw != 0 && target.Actor.BiologyId != definition.Parameter2Raw
            || TargetToolChecksReject(definition, target.Actor.BiologyId))
            diagnostic = "tool-target-template-mismatch";
        else if (!float.IsFinite(definition.RangeCandidate) || definition.RangeCandidate <= 0
            || LocalScenePatrolPosition.DistanceSquared(player.Actor.Position, target.Actor.Position)
                > (double)definition.RangeCandidate * definition.RangeCandidate) diagnostic = "tool-target-out-of-range";
        else if (definition.Events.Any(e => e.SceneKey != Key.MapId)) diagnostic = "tool-event-scene-mismatch";
        else if (target.Placement?.DeathCleanupProfile is null || target.Placement.GeneratorProfile is null)
            diagnostic = $"tool-target-lifecycle-not-qualified:scene={Key.MapId},placement={target.Actor.PlacementId},biology={target.Actor.BiologyId}";
        return diagnostic is null && player is not null && target is not null;
    }
}
