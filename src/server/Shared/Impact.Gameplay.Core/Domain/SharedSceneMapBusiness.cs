using Impact.Map.Runtime;
using Impact.Server.Hosting;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    public IReadOnlyList<MapGameNpcFact> CaptureMapBusinessNpcs(ScenePlayerLease lease, IReadOnlySet<uint> visible)
    {
        lock (gate)
        {
            RequireMapBusinessOwner(lease, out var player, allowObservation: true);
            var facts = new List<MapGameNpcFact>();
            foreach (var id in visible)
            {
                if (!actors.TryGetValue(id, out var target)
                    || NpcInteractionState.ValidateTarget(player.Actor, PublishedActor(target), id, true, target.Actor.BiologyId) is not { } actor) continue;
                if (facts.Count == 128) throw new InvalidDataException("Map NPC source exceeds its qualification budget.");
                var value = actor with { Attributes = null, CombatCache = null, OffensiveCache = null, PatrolMotion = null, AiState = null };
                facts.Add(new(value, new(lease, Key, id, actor.BiologyId, target.Incarnation)));
            }
            return Array.AsReadOnly(facts.OrderBy(value => value.Actor.ActorId).ToArray());
        }
    }
    public void ValidateMapBusinessChange(ScenePlayerLease lease, MapGameSceneChange? change)
    {
        lock (gate)
        {
            RequireMapBusinessOwner(lease, out var player);
            if (change is null) return;
            if (change.RequireOutOfCombat && (!TryGetPlayerMenuExitState(lease, out var menu) || menu!.InCombat))
                throw new InvalidDataException("The GM presentation requires the real actor to leave combat.");
            if (change.Position is { } point && !LocalSceneRegistry.ValidPosition(point))
                throw new InvalidDataException("Map business position is outside the current coordinate domain.");
            if ((change.Position is null) != (change.PositionEpoch is null)
                || change.PositionEpoch is { } epoch && (player.Actor.MovementEpoch == uint.MaxValue || epoch != player.Actor.MovementEpoch + 1))
                throw new InvalidDataException("Map relocation must retain its original next movement epoch.");
            if (change.NpcAuthority is { } npc && (npc.PlayerLease != lease || npc.Scene != Key
                || !actors.TryGetValue(npc.ActorId, out var target) || target.Incarnation != npc.Incarnation
                || NpcInteractionState.ValidateTarget(player.Actor, PublishedActor(target), npc.ActorId, true, npc.BiologyId) is null))
                throw new InvalidDataException("Map business NPC incarnation, ownership or range expired.");
            _ = PreparePlayerBuffRemoval(player, lease, change.RemoveEffects, authorize: false);
        }
    }

    public void InstallMapBusinessChange(ScenePlayerLease lease, MapGameSceneChange? change)
    {
        lock (gate)
        {
            RequireMapBusinessOwner(lease, out var player);
            if (change is null) return;
            if (change.StartItemCast is not null) StopPlayerActions(lease);
            var removal = PreparePlayerBuffRemoval(player, lease, change.RemoveEffects, authorize: false);
            if (!TryPublishPlayerBuffRemoval(lease, removal))
                throw new InvalidDataException("Prepared Map business effect removal remains unresolved.");
            if (change.CurrentHp is { } hp) CommitHealth(player, Math.Min(hp, player.Actor.MaxHp), player.Actor.MaxHp, null);
            if (change.GodMode is { } god) { player.Actor = player.Actor with { GmGodMode = god }; version++; }
            if (change.Position is { } position)
            {
                StopPlayerActions(lease);
                player.Actor = player.Actor with { Position = position, MovementEpoch = change.PositionEpoch!.Value,
                    MovementStopSequence = player.Actor.MovementStopSequence + 1 };
                if (player.ProgressFollower is { } follower)
                {
                    // This cosmetic actor belongs to the owner's progression,
                    // so a relocation carries it instead of leaving it behind.
                    follower.Actor = follower.Actor with { Position = position,
                        PatrolMotion = new(position, follower.Placement!.RunSpeed!.Value, false,
                            (follower.Actor.PatrolMotion?.Revision ?? 0) + 1, -1) };
                    follower.EidolonMotionAt = elapsed;
                }
                version++;
            }
        }
    }

    public bool TryRelocatePlayer(ScenePlayerLease lease, ScenePoint position, out uint nextEpoch)
    {
        nextEpoch = 0;
        if (!Finite(position)) return false;
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(lease, out var player) || !player.Actor.IsAlive || ActorClockReserved(player)
                || PlayerInCombat(lease)) return false;
            StopPlayerActions(lease);
            nextEpoch = Impact.Server.Protocol.MovementPackets.NextPositionEpoch(player.Actor.MovementEpoch);
            player.Actor = player.Actor with
            {
                Position = position,
                MovementEpoch = nextEpoch,
                MovementStopSequence = player.Actor.MovementStopSequence + 1,
                IsSitting = false
            };
            if (player.ProgressFollower is { } follower)
            {
                follower.Actor = follower.Actor with
                {
                    Position = position,
                    PatrolMotion = new(position, follower.Placement!.RunSpeed!.Value, false,
                        (follower.Actor.PatrolMotion?.Revision ?? 0) + 1, -1)
                };
                follower.EidolonMotionAt = elapsed;
            }
            version++;
            return true;
        }
    }

    private void RequireMapBusinessOwner(ScenePlayerLease lease, out Entry player, bool allowObservation = false)
    {
        if (!TryPlayer(lease, out player!) || !(allowObservation && OwnsMapSourceObservation(lease, player)
            || mapActorReservations.TryGetValue(Entity(player), out var root) && root == executingMapReservation))
            throw new InvalidDataException("Map business requires its actual retained action reservation.");
    }
}
